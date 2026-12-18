using System;
using System.Diagnostics;
using Godot;

namespace CSVM.Utils;

/// <summary>The <c>--debug-mem</c> readout: one line splitting the process's memory by holder. The
/// managed heap, Godot's static allocations, textures and buffers sit beside the private bytes.
/// What each figure covers is this module's docs/architecture entry.</summary>
public static class MemoryCensus
{
    private const double Mb = 1024.0 * 1024.0;

    // The render server's figures as the render thread last published them: texture, buffer and
    // video memory, then the pipelines compiled so far.
    private static readonly double[] Published = new double[4];

    /// <summary>The figures as <c>key=value</c> terms in megabytes, ending with
    /// <paramref name="shaders"/>, the shader cache's count, which this layer cannot read. Opens a
    /// process handle, so it is for a suite boundary or a once-a-second tick, never every frame.
    /// Without <paramref name="waitForRender"/> the render figures are the ones the render thread
    /// published at the previous call, so the frame never waits on that thread.</summary>
    public static string Line(int shaders, bool waitForRender = true)
    {
        var render = RenderFigures(waitForRender);
        using var self = Process.GetCurrentProcess();
        // Peak paged bytes is the peak commit charge, the peak private bytes a ledger reserves.
        // The working set is reported only to show how much Windows trimmed.
        return $"priv_mb={self.PrivateMemorySize64 / Mb:0} peak_priv_mb={self.PeakPagedMemorySize64 / Mb:0}"
            + $" ws_mb={self.WorkingSet64 / Mb:0} gc_mb={GC.GetTotalMemory(false) / Mb:0}"
            + $" gc_committed_mb={GC.GetGCMemoryInfo().TotalCommittedBytes / Mb:0}"
            + $" static_mb={Performance.GetMonitor(Performance.Monitor.MemoryStatic) / Mb:0}"
            + $" tex_mb={render[0] / Mb:0} buf_mb={render[1] / Mb:0} vid_mb={render[2] / Mb:0}"
            + $" objects={Performance.GetMonitor(Performance.Monitor.ObjectCount):0}"
            + $" resources={Performance.GetMonitor(Performance.Monitor.ObjectResourceCount):0}"
            + $" nodes={Performance.GetMonitor(Performance.Monitor.ObjectNodeCount):0}"
            + $" pipelines={render[3]:0} shaders={shaders}";
    }

    // ⚠ A render figure read on the main thread under the separate render thread waits for that
    // thread to drain. In flight that froze a busy frame for a second, so a call queued there
    // publishes them instead, as ShaderDiagnostics does.
    private static double[] RenderFigures(bool wait)
    {
        if (wait || RenderingServer.IsOnRenderThread())
        {
            Publish();
        }
        else
        {
            RenderingServer.CallOnRenderThread(Callable.From(Publish));
        }

        lock (Published)
        {
            return (double[])Published.Clone();
        }
    }

    private static void Publish()
    {
        var read = new double[]
        {
            RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed),
            RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.BufferMemUsed),
            RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed),
            RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsCanvas)
                + RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsMesh)
                + RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsSurface)
                + RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsDraw)
                + RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsSpecialization),
        };
        lock (Published)
        {
            read.CopyTo(Published, 0);
        }
    }
}
