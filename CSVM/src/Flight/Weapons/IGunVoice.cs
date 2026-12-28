using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>One gun's firing voice as the gun drives it. <c>Audio.GunVoice</c> is the implementation.</summary>
public interface IGunVoice
{
    /// <summary>Whether the voice sounds now.</summary>
    bool Sounding { get; }

    /// <summary>The gun is firing from <paramref name="worldPos"/>: the voice moves there and renews its lease.</summary>
    void Renew(Vector3 worldPos);

    /// <summary>Ages the lease by one sim step and silences the voice when it runs out.</summary>
    void Tick(float dt);

    /// <summary>Drops the lease and silences the voice at once.</summary>
    void Stop();
}

/// <summary>Where a gun gets its voice from. <c>Audio.GunVoiceHome</c> is the implementation.</summary>
public interface IGunVoices
{
    /// <summary>Builds the voice for the cue <paramref name="sndName"/>, or null when that cue does not resolve.
    /// The <paramref name="label"/> names the gun in the log. One renewal lasts <paramref name="leaseSeconds"/>.</summary>
    IGunVoice? Attach(string? sndName, string label, float leaseSeconds);
}
