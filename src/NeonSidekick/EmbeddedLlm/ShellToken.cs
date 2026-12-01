using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// The shell's admin drop on Windows (2026-11-30, the shell sandboxing plan's §3, the user's call: always on, no setting): whether the
/// app's token is elevated, and a normal-user token for the shell's children when it is: Safer's <c>NORMALUSER</c> level over the app's
/// own token (Administrators made deny-only), then its integrity label set to Medium by hand, always, since Safer is reported to leave
/// the caller's High label in place and a High process can still write High objects and isn't held back by UIPI. The guarded way into
/// <see cref="TokenNative"/>; every member answers false or an error off Windows.
/// </summary>
internal static class ShellToken
{
    private static readonly Lazy<bool> s_elevated = new(() => ReadElevation().Elevated);

    /// <summary>Whether the app's own token is elevated, read once; false off Windows or when it can't be read.</summary>
    public static bool IsElevated => s_elevated.Value;

    /// <summary>
    /// The app's token as <c>TokenElevation</c> and <c>TokenElevationType</c> read it (1 default, 2 full, 3 limited; a runner with UAC off
    /// reports a full admin token as default), and why not when it couldn't be read. The test's log line.
    /// </summary>
    public static (bool Elevated, int ElevationType, string Error) ReadElevation()
    {
        if (!OperatingSystem.IsWindows())
        {
            return (false, 0, "not Windows");
        }

        if (!TokenNative.OpenProcessToken(JobObjectNative.GetCurrentProcess(), TokenNative.TokenQuery, out nint token))
        {
            return (false, 0, LastError("OpenProcessToken"));
        }

        try
        {
            uint elevated = 0;
            if (!TokenNative.GetTokenInformation(token, TokenNative.TokenElevation, ref elevated, sizeof(uint), out _))
            {
                return (false, 0, LastError("GetTokenInformation (TokenElevation)"));
            }

            uint type = 0;
            TokenNative.GetTokenInformation(token, TokenNative.TokenElevationType, ref type, sizeof(uint), out _);
            return (elevated != 0, (int)type, "");
        }
        finally
        {
            JobObjectNative.CloseHandle(token);
        }
    }

    /// <summary>
    /// A normal-user primary token made from the app's own (Safer <c>NORMALUSER</c>), its label set to Medium; the caller closes it. 0 and
    /// why when a step failed: the caller refuses the command (fail closed).
    /// </summary>
    public static (nint Token, string Error) NormalUser()
    {
        if (!OperatingSystem.IsWindows())
        {
            return (0, "not Windows");
        }

        if (!TokenNative.SaferCreateLevel(TokenNative.SaferScopeIdUser, TokenNative.SaferLevelIdNormalUser, TokenNative.SaferLevelOpen, out nint level, 0))
        {
            return (0, LastError("SaferCreateLevel"));
        }

        nint token;
        try
        {
            if (!TokenNative.SaferComputeTokenFromLevel(level, 0, out token, 0, 0))
            {
                return (0, LastError("SaferComputeTokenFromLevel"));
            }
        }
        finally
        {
            TokenNative.SaferCloseLevel(level);
        }

        string labelError = SetMediumLabel(token);
        if (labelError.Length > 0)
        {
            JobObjectNative.CloseHandle(token);
            return (0, labelError);
        }

        return (token, "");
    }

    /// <summary>Sets <paramref name="token"/>'s integrity label to Medium (<c>S-1-16-8192</c>); "" when done, else why.</summary>
    internal static unsafe string SetMediumLabel(nint token)
    {
        if (!OperatingSystem.IsWindows())
        {
            return "not Windows";
        }

        byte* sid = stackalloc byte[TokenNative.MaxSidSize];
        uint size = TokenNative.MaxSidSize;
        if (!TokenNative.CreateWellKnownSid(TokenNative.WinMediumLabelSid, 0, (nint)sid, ref size))
        {
            return LastError("CreateWellKnownSid");
        }

        var label = new TokenNative.TokenMandatoryLabel { Label = new TokenNative.SidAndAttributes { Sid = (nint)sid, Attributes = TokenNative.SeGroupIntegrity } };
        uint length = (uint)sizeof(TokenNative.TokenMandatoryLabel) + TokenNative.GetLengthSid((nint)sid);
        return TokenNative.SetTokenInformation(token, TokenNative.TokenIntegrityLevel, ref label, length) ? "" : LastError("SetTokenInformation (TokenIntegrityLevel)");
    }

    /// <summary>The integrity label's RID <paramref name="token"/> carries (<c>0x2000</c> Medium, <c>0x3000</c> High), or why not.</summary>
    internal static (uint Rid, string Error) LabelRid(nint token)
    {
        if (!OperatingSystem.IsWindows())
        {
            return (0, "not Windows");
        }

        nint buffer = Marshal.AllocHGlobal(256);
        try
        {
            if (!TokenNative.GetTokenInformation(token, TokenNative.TokenIntegrityLevel, buffer, 256, out _))
            {
                return (0, LastError("GetTokenInformation (TokenIntegrityLevel)"));
            }

            nint sid = Marshal.ReadIntPtr(buffer);
            byte count = Marshal.ReadByte(TokenNative.GetSidSubAuthorityCount(sid));
            return count == 0 ? (0, "the label SID has no sub-authority") : ((uint)Marshal.ReadInt32(TokenNative.GetSidSubAuthority(sid, (uint)(count - 1))), "");
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>The label RID of a running <paramref name="process"/>'s own token, so a test proves the label on the process, not only on the token handed in.</summary>
    internal static (uint Rid, string Error) ProcessLabelRid(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        if (!OperatingSystem.IsWindows())
        {
            return (0, "not Windows");
        }

        if (!TokenNative.OpenProcessToken(process.Handle, TokenNative.TokenQuery, out nint token))
        {
            return (0, LastError("OpenProcessToken"));
        }

        try
        {
            return LabelRid(token);
        }
        finally
        {
            JobObjectNative.CloseHandle(token);
        }
    }

    /// <summary>Whether a running <paramref name="process"/>'s token is an AppContainer's (<c>TokenIsAppContainer</c>), or why not: the smoke's proof.</summary>
    internal static (bool IsAppContainer, string Error) ProcessIsAppContainer(nint processHandle)
    {
        if (!OperatingSystem.IsWindows())
        {
            return (false, "not Windows");
        }

        if (!TokenNative.OpenProcessToken(processHandle, TokenNative.TokenQuery, out nint token))
        {
            return (false, LastError("OpenProcessToken"));
        }

        try
        {
            uint value = 0;
            return TokenNative.GetTokenInformation(token, TokenNative.TokenIsAppContainer, ref value, sizeof(uint), out _)
                ? (value != 0, "")
                : (false, LastError("GetTokenInformation (TokenIsAppContainer)"));
        }
        finally
        {
            JobObjectNative.CloseHandle(token);
        }
    }

    /// <summary>Closes a token <see cref="NormalUser"/> made. A no-op for 0 and off Windows.</summary>
    internal static void Close(nint token)
    {
        if (OperatingSystem.IsWindows() && token != 0)
        {
            JobObjectNative.CloseHandle(token);
        }
    }

    private static string LastError(string call) =>
        string.Create(CultureInfo.InvariantCulture, $"{call} failed (error {Marshal.GetLastPInvokeError()})");
}
