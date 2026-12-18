using Microsoft.ML.OnnxRuntime;

namespace NeonSidekick.Speech;

/// <summary>
/// ONNX Runtime's environment released before the process's C exit, off Windows (2026-10-06 in <c>Program.cs</c>; one method since 2026-12-18).
/// ORT 1.22 keeps its environment in a static <c>std::unique_ptr&lt;OrtEnv&gt;</c>, and that pointer's destructor, run by
/// <c>exit()</c>'s <c>__cxa_finalize</c>, calls <c>onnxruntime::webgpu::WebGpuContextFactory::Cleanup()</c>, which locks the static
/// <c>WebGpuContextFactory::mutex_</c> that was destroyed before it: <c>pthread_mutex_lock</c> answers EINVAL, libc++ throws
/// <c>system_error</c> ("mutex lock failed: Invalid argument") out of a static destructor, and the process aborts with 134. Released here
/// while the mutex still lives, the pointer is empty by the time <c>exit()</c> runs.
/// <para>The app calls it last in <c>Program.cs</c>; the test assembly calls it from <see cref="AppDomain.ProcessExit"/> (its <c>ModuleInit</c>),
/// which .NET runs before the host returns to <c>exit()</c>. The test host had no such call until 2026-12-18: the smoke's ONNX and Kokoro
/// probes make an environment, and about 4 test runs in 10 on a Mac aborted at exit with every test passed. The reports blamed Whisper,
/// since ggml's terminate handler (<c>ggml_uncaught_exception</c>, installed when Whisper.net loads ggml) is the one that caught it;
/// a <c>pthread_mutex_lock</c> interposer named ORT's mutex and the destructor that took it (the Mac pass of 2026-12-18).</para>
/// </summary>
public static class OnnxRuntimeExit
{
    /// <summary>Releases the environment when something made one. Windows ends the process without the C exit's destructors, so it is left there.</summary>
    public static void Release()
    {
        if (!OperatingSystem.IsWindows() && OrtEnv.IsCreated)
        {
            OrtEnv.Instance().Dispose();
        }
    }
}
