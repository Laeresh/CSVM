using System;
using System.IO;

namespace CSVM.Mech3.Files;

/// <summary>
/// Minimal WAV reader for the game's sound extractions (soundsh/soundsl.zbd → WAVs).
/// The game ships MS ADPCM (format 2, 4-bit, 22050 Hz), which Godot's AudioStreamWav cannot
/// load, so it is decoded to 16-bit PCM here. Plain PCM 8/16-bit passes through. A sound pack's
/// 24-bit PCM and 32-bit float files, plain or extensible, are narrowed to 16-bit too.
/// Pure C# (no Godot types) so the decoder can be exercised standalone.
/// </summary>
public sealed class WavFile
{
    public short[] Samples = Array.Empty<short>(); // interleaved PCM16
    public int Channels;
    public int SampleRate;

    private static readonly int[] AdaptTable =
    {
        230, 230, 230, 230, 307, 409, 512, 614,
        768, 614, 512, 409, 307, 230, 230, 230,
    };

    public int Frames => Channels == 0 ? 0 : Samples.Length / Channels;

    /// <summary><see cref="Parse"/>, refusing more than two channels or no frames with an
    /// <see cref="InvalidDataException"/>: the mixer plays only mono or stereo. A sound pack's file
    /// goes through here, so a surround or empty export plays the original instead.</summary>
    public static WavFile ParseMonoOrStereo(byte[] bytes)
    {
        var wav = Parse(bytes);
        if (wav.Channels > 2)
            throw new InvalidDataException($"{wav.Channels} channels, where the mixer plays mono or stereo");
        if (wav.Frames == 0)
            throw new InvalidDataException("no sample frames");
        return wav;
    }

    public static WavFile Parse(byte[] bytes)
    {
        if (bytes.Length < 12 || BitConverter.ToUInt32(bytes, 0) != 0x46464952 /*RIFF*/
            || BitConverter.ToUInt32(bytes, 8) != 0x45564157 /*WAVE*/)
            throw new InvalidDataException("not a RIFF/WAVE file");

        int fmtTag = 0, channels = 0, rate = 0, blockAlign = 0, bits = 0;
        int samplesPerBlock = 0, factSamples = 0;
        short[] coef1 = Array.Empty<short>(), coef2 = Array.Empty<short>();
        int dataOffset = -1, dataLength = 0;

        for (int pos = 12; pos + 8 <= bytes.Length;)
        {
            uint id = BitConverter.ToUInt32(bytes, pos);
            int size = BitConverter.ToInt32(bytes, pos + 4);
            int body = pos + 8;
            // A piped ffmpeg export's 'data' says 0xFFFFFFFF, so such a chunk reads to the file's end.
            // A negative size would otherwise step the walk back or hold it in place.
            if (size < 0 || size > bytes.Length - body)
                size = bytes.Length - body;
            switch (id)
            {
                case 0x20746d66: // 'fmt '
                    fmtTag = BitConverter.ToUInt16(bytes, body);
                    channels = BitConverter.ToUInt16(bytes, body + 2);
                    rate = BitConverter.ToInt32(bytes, body + 4);
                    blockAlign = BitConverter.ToUInt16(bytes, body + 12);
                    bits = BitConverter.ToUInt16(bytes, body + 14);
                    // WAVE_FORMAT_EXTENSIBLE names its real tag in the subformat GUID's first two bytes.
                    if (fmtTag == 0xFFFE && size >= 26)
                        fmtTag = BitConverter.ToUInt16(bytes, body + 24);
                    if (fmtTag == 2 && size >= 22)
                    {
                        samplesPerBlock = BitConverter.ToUInt16(bytes, body + 18);
                        int numCoef = BitConverter.ToUInt16(bytes, body + 20);
                        coef1 = new short[numCoef];
                        coef2 = new short[numCoef];
                        for (int i = 0; i < numCoef && body + 22 + i * 4 + 4 <= body + size; i++)
                        {
                            coef1[i] = BitConverter.ToInt16(bytes, body + 22 + i * 4);
                            coef2[i] = BitConverter.ToInt16(bytes, body + 24 + i * 4);
                        }
                    }
                    break;
                case 0x74636166: // 'fact', decoded sample count per channel
                    factSamples = BitConverter.ToInt32(bytes, body);
                    break;
                case 0x61746164: // 'data'
                    dataOffset = body;
                    dataLength = size;
                    break;
            }
            pos = body + size + (size & 1);
        }
        if (dataOffset < 0 || channels == 0)
            throw new InvalidDataException("WAV missing fmt/data chunk");

        var wav = new WavFile { Channels = channels, SampleRate = rate };
        switch (fmtTag)
        {
            case 1 when bits == 16:
                wav.Samples = new short[dataLength / 2];
                Buffer.BlockCopy(bytes, dataOffset, wav.Samples, 0, wav.Samples.Length * 2);
                break;
            case 1 when bits == 8: // unsigned 8-bit
                wav.Samples = new short[dataLength];
                for (int i = 0; i < dataLength; i++)
                    wav.Samples[i] = (short)((bytes[dataOffset + i] - 128) << 8);
                break;
            case 1 when bits == 24: // a sound pack's studio export; the top 16 bits are kept
                wav.Samples = new short[dataLength / 3];
                for (int i = 0; i < wav.Samples.Length; i++)
                    wav.Samples[i] = BitConverter.ToInt16(bytes, dataOffset + i * 3 + 1);
                break;
            case 3 when bits == 32: // IEEE float
                wav.Samples = new short[dataLength / 4];
                for (int i = 0; i < wav.Samples.Length; i++)
                {
                    float f = BitConverter.ToSingle(bytes, dataOffset + i * 4);
                    wav.Samples[i] = (short)Math.Round(Math.Clamp(float.IsFinite(f) ? f : 0f, -1f, 1f) * short.MaxValue);
                }
                break;
            case 2:
                wav.Samples = DecodeMsAdpcm(bytes, dataOffset, dataLength,
                    channels, blockAlign, samplesPerBlock, coef1, coef2, factSamples);
                break;
            default:
                throw new NotSupportedException($"WAV format {fmtTag}/{bits}-bit not supported");
        }
        return wav;
    }

    /// <summary>Whether the sound holds one level throughout: half a second to ten seconds long,
    /// no 50 ms stretch more than 12 dB under the loudest. An engine or wind loop is; a gun's
    /// shot and decay, a beeper's tone and silence and a music track are not.</summary>
    public bool IsSteady()
    {
        int window = SampleRate / 20;
        if (window < 1 || Frames < window * 10 || Frames > SampleRate * 10)
            return false;
        double quietest = double.MaxValue, loudest = 0;
        for (int start = 0; start + window <= Frames; start += window)
        {
            double power = 0;
            for (int i = start * Channels; i < (start + window) * Channels; i++)
                power += (double)Samples[i] * Samples[i];
            quietest = Math.Min(quietest, power);
            loudest = Math.Max(loudest, power);
        }
        return quietest * 16 >= loudest;
    }

    /// <summary>Makes a whole-length loop wrap without a pop. The shipped external engine loops
    /// and the wind loop need it, and the original plays their pop. A steady sound
    /// (<see cref="IsSteady"/>) loses its last 50 ms, crossfaded at equal power into its start.
    /// Any other keeps its shape: half the end-to-start jump is ramped out of the tail and half
    /// into the head, over 10 ms each.</summary>
    public void CloseLoopSeam()
    {
        if (IsSteady())
        {
            int fade = SampleRate / 20, kept = Frames - fade;
            for (int i = 0; i < fade * Channels; i++)
            {
                // Frame 0 becomes the frame after the last one kept, so the wrap continues the file.
                var (sin, cos) = MathF.SinCos(MathF.PI / 2 * (i / Channels) / fade);
                float mixed = (Samples[i] * sin) + (Samples[(kept * Channels) + i] * cos);
                Samples[i] = (short)Math.Clamp(MathF.Round(mixed), short.MinValue, short.MaxValue);
            }
            Array.Resize(ref Samples, kept * Channels);
            return;
        }

        int frames = Frames;
        int ramp = Math.Min(SampleRate / 100, frames / 4);
        if (ramp < 1)
            return;
        for (int c = 0; c < Channels; c++)
        {
            float half = (Samples[c] - Samples[((frames - 1) * Channels) + c]) / 2f;
            for (int i = 0; i < ramp; i++)
            {
                float gain = half * (ramp - i) / ramp; // full at the seam, zero one ramp away
                Nudge((i * Channels) + c, -gain);
                Nudge(((frames - 1 - i) * Channels) + c, gain);
            }
        }

        void Nudge(int index, float by) =>
            Samples[index] = (short)Math.Clamp(MathF.Round(Samples[index] + by), short.MinValue, short.MaxValue);
    }

    private static short[] DecodeMsAdpcm(byte[] d, int offset, int length, int channels,
        int blockAlign, int samplesPerBlock, short[] coef1, short[] coef2, int factSamples)
    {
        if (blockAlign == 0)
            throw new InvalidDataException("MS ADPCM block align 0");
        int blocks = length / blockAlign;
        int totalFrames = blocks * samplesPerBlock;
        if (factSamples > 0)
            totalFrames = Math.Min(totalFrames, factSamples);
        var outBuf = new short[totalFrames * channels];
        int outFrame = 0;

        var pred = new int[channels];
        var delta = new int[channels];
        var s1 = new int[channels];
        var s2 = new int[channels];

        for (int b = 0; b < blocks && outFrame < totalFrames; b++)
        {
            int p = offset + b * blockAlign;
            for (int c = 0; c < channels; c++)
                pred[c] = Math.Min((int)d[p++], coef1.Length - 1);
            for (int c = 0; c < channels; c++, p += 2)
                delta[c] = BitConverter.ToInt16(d, p);
            for (int c = 0; c < channels; c++, p += 2)
                s1[c] = BitConverter.ToInt16(d, p);
            for (int c = 0; c < channels; c++, p += 2)
                s2[c] = BitConverter.ToInt16(d, p);

            // the two header samples are the first two output frames (s2 is older)
            for (int c = 0; c < channels; c++)
                outBuf[outFrame * channels + c] = (short)s2[c];
            if (++outFrame >= totalFrames) break;
            for (int c = 0; c < channels; c++)
                outBuf[outFrame * channels + c] = (short)s1[c];
            if (++outFrame >= totalFrames) break;

            int blockEnd = offset + Math.Min((b + 1) * blockAlign, length);
            int nibbleIndex = 0; // even = high nibble; channels alternate per nibble
            int framesLeft = Math.Min(samplesPerBlock, totalFrames - outFrame + 2) - 2;
            for (int i = 0; i < framesLeft * channels && p < blockEnd; i++)
            {
                int nibble = (nibbleIndex++ & 1) == 0 ? d[p] >> 4 : d[p++] & 0xF;
                int c = i % channels;
                int signed = nibble >= 8 ? nibble - 16 : nibble;
                int predicted = ((s1[c] * coef1[pred[c]] + s2[c] * coef2[pred[c]]) >> 8)
                                + signed * delta[c];
                predicted = Math.Clamp(predicted, short.MinValue, short.MaxValue);
                s2[c] = s1[c];
                s1[c] = predicted;
                delta[c] = Math.Max((AdaptTable[nibble] * delta[c]) >> 8, 16);
                outBuf[outFrame * channels + c] = (short)predicted;
                if (c == channels - 1 && ++outFrame >= totalFrames)
                    break;
            }
        }
        if (outFrame < totalFrames)
            Array.Resize(ref outBuf, outFrame * channels);
        return outBuf;
    }
}
