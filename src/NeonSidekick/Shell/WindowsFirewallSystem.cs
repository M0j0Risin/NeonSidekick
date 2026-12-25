using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using NeonSidekick.Diagnostics;
using NeonSidekick.Services;
using NeonSidekick.Tasks;

namespace NeonSidekick.Shell;

/// <summary>
/// Windows Firewall as isolation's <c>custom</c> reads it (2026-12-24), without an administrator and without changing anything: the rules from the
/// registry (all of a PC's, about 700, in some 20 ms; the COM list takes five times that), and whether they are applied from three places, since each
/// alone still reads "on" while another is not: the service (<c>MpsSvc</c>), <c>INetFwPolicy2</c> with the policy keys, and <c>INetFwProducts</c> for a
/// product that has taken the rules over. The COM calls go through raw vtables as <see cref="TaskNative"/>'s do; the slots are the SDK's
/// <c>netfw.h</c>, and the smoke's <c>shell:firewall</c> is their proof in the published build. The second reading runs on a thread of its own for at
/// most <see cref="ReadLimit"/>: a service, a policy or a COM server that hangs reads as unreadable, which refuses the command. Excluded from coverage.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe partial class WindowsFirewallSystem(IServiceSystem services) : IFirewallSystem
{
    private const string RulesKey = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules";
    private const string PolicyKey = @"SOFTWARE\Policies\Microsoft\WindowsFirewall";
    private const string FirewallService = "MpsSvc";

    /// <summary>How long <see cref="InCharge"/> waits for its answer, some tens of milliseconds on a healthy PC.</summary>
    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(5);

    private static readonly Guid ClsidPolicy = new("e2b3c97f-6ae1-41ac-817a-f6f92166d7dd");
    private static readonly Guid IidPolicy = new("98325047-c671-4174-8d81-defcd3f03186");
    private static readonly Guid ClsidProducts = new("cc19079b-8272-4d73-bb70-cdb533527b61");
    private static readonly Guid IidProducts = new("39eb36e0-2097-40bd-8af2-63a13b525362");

    // Each interface is dual: IUnknown and IDispatch take the first seven slots.
    private const int PolicyFirewallEnabled = 8;
    private const int PolicyExcludedInterfaces = 10;
    private const int PolicyModifyState = 28;
    private const int ProductsCount = 7;
    private const int ProductsItem = 9;
    private const int ProductCategories = 7;

    private const int ModifyStateOverridden = 1;
    private const int CategoryFirewall = 2;
    private const ushort VtNull = 1;
    private const ushort VtArray = 0x2000;
    private const uint ClsctxInprocServer = 0x1;

    /// <inheritdoc/>
    public IReadOnlyList<string>? Rules()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(RulesKey);
            return key is null ? null : [.. key.GetValueNames().Select(name => key.GetValue(name)).OfType<string>()];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "isolation: the firewall rules couldn't be read: " + ex.Message);
            return null;
        }
    }

    /// <inheritdoc/>
    public FirewallState InCharge()
    {
        try
        {
            return OnMta(Judge);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "isolation: whether Windows Firewall is in charge couldn't be read: " + ex.Message);
            return FirewallState.Unreadable;
        }
    }

    /// <summary>The service, the policy keys, then COM: the first that isn't in order.</summary>
    private FirewallState Judge()
    {
        if (services.Run(ServiceTarget.Local, session => session.Status(FirewallService)).State != ServiceRunState.Running)
        {
            return FirewallState.ServiceStopped;
        }

        // An administrator's policy can leave this PC's own rules out; its private profile's key is PrivateProfile, not StandardProfile.
        foreach (string profile in new[] { "DomainProfile", "PrivateProfile", "StandardProfile", "PublicProfile" })
        {
            using var key = Registry.LocalMachine.OpenSubKey(PolicyKey + "\\" + profile);
            if (key?.GetValue("AllowLocalPolicyMerge") is 0)
            {
                return FirewallState.PolicyOverrides;
            }
        }

        return Policy() is not FirewallState.Match and var why ? why : Products();
    }

    /// <summary>
    /// <paramref name="work"/> on a short MTA thread of its own, so no caller's apartment is chosen for it (as <see cref="WindowsTaskSystem"/>). Past
    /// <see cref="ReadLimit"/> (2026-12-24, the review's #8) the answer is unreadable and the thread, a background one, is left behind: nothing can
    /// end a call that hangs inside Windows.
    /// </summary>
    private static FirewallState OnMta(Func<FirewallState> work)
    {
        var state = FirewallState.Unreadable;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            int co = TaskNative.CoInitializeEx(0, TaskNative.CoinitMultithreaded);
            try
            {
                TaskNative.Check(co == TaskNative.RpcEChangedMode ? 0 : co, "CoInitializeEx");
                state = work();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                if (co >= 0)
                {
                    TaskNative.CoUninitialize();
                }
            }
        })
        {
            IsBackground = true,
            Name = "firewall",
        };
        thread.Start();
        if (!thread.Join(ReadLimit))
        {
            DiagnosticLog.Warn(ShellKinds.Category, "isolation: whether Windows Firewall is in charge didn't come back in time; read as unreadable");
            return FirewallState.Unreadable;
        }

        return failure is null ? state : throw new InvalidOperationException(failure.Message, failure);
    }

    /// <summary>On for all three network types (a laptop changes networks under a running command) and every connection, and no Group Policy over it.</summary>
    private static FirewallState Policy()
    {
        nint policy = Create(ClsidPolicy, IidPolicy, "NetFwPolicy2");
        try
        {
            foreach (int profile in new[] { 1, 2, 4 })
            {
                short enabled = 0;
                TaskNative.Check(((delegate* unmanaged<nint, int, short*, int>)Slot(policy, PolicyFirewallEnabled))(policy, profile, &enabled), "INetFwPolicy2.FirewallEnabled");
                if (enabled == 0)
                {
                    return FirewallState.Off;
                }

                if (ExcludesAny(policy, profile))
                {
                    return FirewallState.ConnectionExcluded;
                }
            }

            return TaskNative.GetInt(policy, PolicyModifyState, "INetFwPolicy2.LocalPolicyModifyState") == ModifyStateOverridden
                ? FirewallState.PolicyOverrides
                : FirewallState.Match;
        }
        finally
        {
            TaskNative.Release(policy);
        }
    }

    /// <summary>
    /// Whether the firewall is switched off for any connection under <paramref name="profile"/> (2026-12-24, the review's #3): the profile still reads
    /// "on" then, and no rule applies on that connection. Nothing or an empty list is none; a shape that can't be read counts as one.
    /// </summary>
    private static bool ExcludesAny(nint policy, int profile)
    {
        TaskNative.Variant interfaces = default;
        TaskNative.Check(((delegate* unmanaged<nint, int, TaskNative.Variant*, int>)Slot(policy, PolicyExcludedInterfaces))(policy, profile, &interfaces), "INetFwPolicy2.ExcludedInterfaces");
        try
        {
            if (interfaces.Type is TaskNative.Variant.Empty or VtNull)
            {
                return false;
            }

            return (interfaces.Type & VtArray) == 0 || SafeArrayGetLBound(interfaces.Pointer, 1, out int low) < 0
                || SafeArrayGetUBound(interfaces.Pointer, 1, out int high) < 0 || high >= low;
        }
        finally
        {
            _ = VariantClear(&interfaces);
        }
    }

    /// <summary>No other product registered as owning the firewall rules; one whose categories can't be read counts as owning them.</summary>
    private static FirewallState Products()
    {
        nint products = Create(ClsidProducts, IidProducts, "NetFwProducts");
        try
        {
            int count = TaskNative.GetInt(products, ProductsCount, "INetFwProducts.Count");
            for (int i = 0; i < count; i++)
            {
                nint product = 0;
                TaskNative.Check(((delegate* unmanaged<nint, int, nint*, int>)Slot(products, ProductsItem))(products, i, &product), "INetFwProducts.Item");
                try
                {
                    if (OwnsFirewall(product))
                    {
                        return FirewallState.OtherProduct;
                    }
                }
                finally
                {
                    TaskNative.Release(product);
                }
            }

            return FirewallState.Match;
        }
        finally
        {
            TaskNative.Release(products);
        }
    }

    private static bool OwnsFirewall(nint product)
    {
        TaskNative.Variant categories = default;
        TaskNative.Check(((delegate* unmanaged<nint, TaskNative.Variant*, int>)Slot(product, ProductCategories))(product, &categories), "INetFwProduct.RuleCategories");
        try
        {
            if ((categories.Type & VtArray) == 0 || SafeArrayGetLBound(categories.Pointer, 1, out int low) < 0 || SafeArrayGetUBound(categories.Pointer, 1, out int high) < 0)
            {
                return true;
            }

            bool variants = (categories.Type & ~VtArray) == 12;   // VT_VARIANT; otherwise the array's own numbers
            for (int i = low; i <= high; i++)
            {
                TaskNative.Variant item = default;
                if (SafeArrayGetElement(categories.Pointer, &i, variants ? &item : &item.Int) < 0 || item.Int == CategoryFirewall)
                {
                    return true;
                }
            }

            return false;
        }
        finally
        {
            _ = VariantClear(&categories);
        }
    }

    private static nint Create(Guid clsid, Guid iid, string what)
    {
        nint instance = 0;
        TaskNative.Check(CoCreateInstance(&clsid, 0, ClsctxInprocServer, &iid, &instance), "CoCreateInstance(" + what + ")");
        return instance;
    }

    private static nint Slot(nint instance, int slot) => (*(nint**)instance)[slot];

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* instance);

    [LibraryImport("oleaut32.dll")]
    private static partial int SafeArrayGetLBound(nint array, uint dimension, out int bound);

    [LibraryImport("oleaut32.dll")]
    private static partial int SafeArrayGetUBound(nint array, uint dimension, out int bound);

    [LibraryImport("oleaut32.dll")]
    private static partial int SafeArrayGetElement(nint array, int* index, void* value);

    [LibraryImport("oleaut32.dll")]
    private static partial int VariantClear(TaskNative.Variant* variant);
}
