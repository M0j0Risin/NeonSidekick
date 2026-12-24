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
/// <c>netfw.h</c>, and the smoke's <c>shell:firewall</c> is their proof in the published build. Excluded from coverage.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe partial class WindowsFirewallSystem(IServiceSystem services) : IFirewallSystem
{
    private const string RulesKey = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules";
    private const string PolicyKey = @"SOFTWARE\Policies\Microsoft\WindowsFirewall";
    private const string FirewallService = "MpsSvc";

    private static readonly Guid ClsidPolicy = new("e2b3c97f-6ae1-41ac-817a-f6f92166d7dd");
    private static readonly Guid IidPolicy = new("98325047-c671-4174-8d81-defcd3f03186");
    private static readonly Guid ClsidProducts = new("cc19079b-8272-4d73-bb70-cdb533527b61");
    private static readonly Guid IidProducts = new("39eb36e0-2097-40bd-8af2-63a13b525362");

    // Each interface is dual: IUnknown and IDispatch take the first seven slots.
    private const int PolicyFirewallEnabled = 8;
    private const int PolicyModifyState = 28;
    private const int ProductsCount = 7;
    private const int ProductsItem = 9;
    private const int ProductCategories = 7;

    private const int ModifyStateOverridden = 1;
    private const int CategoryFirewall = 2;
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

            return OnMta(() => Policy() is not FirewallState.Match and var why ? why : Products());
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "isolation: whether Windows Firewall is in charge couldn't be read: " + ex.Message);
            return FirewallState.Unreadable;
        }
    }

    /// <summary><paramref name="work"/> on a short MTA thread of its own, so no caller's apartment is chosen for it (as <see cref="WindowsTaskSystem"/>).</summary>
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
        thread.Join();
        return failure is null ? state : throw new InvalidOperationException(failure.Message, failure);
    }

    /// <summary>On for all three network types (a laptop changes networks under a running command), and no Group Policy over it.</summary>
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
