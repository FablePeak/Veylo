using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Veylo.Services;

namespace Veylo.Desktop;

/// <summary>
/// Reads the address bar of a Chromium browser's window through UI Automation, the interface screen readers use.
/// Only that one control is asked for, and only in the window the search was opened over.
/// </summary>
sealed partial class BrowserPageReader : IOpenPageReader
{
    const int ClassNameProperty = 30012;
    const int ValueProperty = 30045;
    const int Descendants = 4;
    const uint InProcess = 1;

    /// <summary>Chromium's class of the address bar. It is not translated.</summary>
    const string AddressBar = "OmniboxViewViews";

    // Other programs built on Chromium have no address bar, and asking them would only switch their accessibility on.
    static readonly string[] Browsers = ["msedge", "chrome", "brave", "vivaldi"];

    public Uri? Read(nint window)
    {
        try
        {
            _ = GetWindowThreadProcessId(window, out var id);
            using var process = Process.GetProcessById((int)id);
            if (!Browsers.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase)) return null;
            return OpenPage.FromAddressBar(AddressBarText(window));
        }
        catch (Exception error)
        {
            // The window closed, or the browser did not answer. The palette works without the page.
            Debug.WriteLine(error);
            return null;
        }
    }

    static unsafe string? AddressBarText(nint window)
    {
        // Already initialized is fine.
        _ = CoInitializeEx(0, 0);
        var automationClass = new Guid("ff48dba4-60ef-4201-aa87-54103eef594e");
        var automationInterface = typeof(IAutomation).GUID;
        Marshal.ThrowExceptionForHR(CoCreateInstance(in automationClass, 0, InProcess, in automationInterface, out var pointer));
        var wrappers = new StrategyBasedComWrappers();
        var automation = (IAutomation)wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.None);
        _ = Marshal.Release(pointer);

        var browser = automation.ElementFromHandle(window);
        var wanted = ComVariant.Create(new BStrWrapper(AddressBar));
        ComVariant found = default;
        nint condition = 0;
        try
        {
            condition = automation.CreatePropertyCondition(ClassNameProperty, (nint)(&wanted));
            if (browser.FindFirst(Descendants, condition) is not { } bar) return null;
            bar.GetCurrentPropertyValue(ValueProperty, (nint)(&found));
            return found.VarType == VarEnum.VT_BSTR ? found.As<string>() : null;
        }
        finally
        {
            if (condition != 0) _ = Marshal.Release(condition);
            wanted.Dispose();
            found.Dispose();
        }
    }

    // The two interfaces of UI Automation, cut off after the last method used. The methods not used only hold their
    // places in the table and must never be called.

    [GeneratedComInterface]
    [Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee")]
    internal partial interface IAutomation
    {
        void CompareElements();
        void CompareRuntimeIds();
        void GetRootElement();
        IAutomationElement ElementFromHandle(nint window);
        void ElementFromPoint();
        void GetFocusedElement();
        void GetRootElementBuildCache();
        void ElementFromHandleBuildCache();
        void ElementFromPointBuildCache();
        void GetFocusedElementBuildCache();
        void CreateTreeWalker();
        void GetControlViewWalker();
        void GetContentViewWalker();
        void GetRawViewWalker();
        void GetRawViewCondition();
        void GetControlViewCondition();
        void GetContentViewCondition();
        void CreateCacheRequest();
        void CreateTrueCondition();
        void CreateFalseCondition();
        // The value is a VARIANT by value in C. It is larger than a register, so the call passes its address.
        nint CreatePropertyCondition(int property, nint value);
    }

    [GeneratedComInterface]
    [Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e")]
    internal partial interface IAutomationElement
    {
        void SetFocus();
        void GetRuntimeId();
        IAutomationElement? FindFirst(int scope, nint condition);
        void FindAll();
        void FindFirstBuildCache();
        void FindAllBuildCache();
        void BuildUpdatedCache();
        void GetCurrentPropertyValue(int property, nint value);
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint concurrency);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid interfaceId, out nint instance);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);
}
