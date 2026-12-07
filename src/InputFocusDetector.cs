using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace PromptSpark
{
    /// <summary>
    /// Detects whether the current keyboard focus is inside an editable text input box
    /// (as opposed to read-only page text, documents, file lists, or UI chrome).
    /// Layer 1: Win32 fast path (GetGUIThreadInfo + Edit/RichEdit style checks).
    /// Layer 2: Windows native UIA3 COM (IUIAutomation8 / IUIAutomation) on an MTA thread with timeout.
    /// </summary>
    public static class InputFocusDetector
    {
        private enum EditableVerdict
        {
            Editable,
            ReadOnly,
            Unknown
        }

        // UIA3 Property IDs
        private const int UIA_ControlTypePropertyId = 30003;
        private const int UIA_IsEnabledPropertyId = 30010;
        private const int UIA_ClassNamePropertyId = 30012;
        private const int UIA_IsPasswordPropertyId = 30019;
        private const int UIA_IsValuePatternAvailablePropertyId = 30043;
        private const int UIA_ValueIsReadOnlyPropertyId = 30046;
        private const int UIA_AriaRolePropertyId = 30101;
        private const int UIA_AriaPropertiesPropertyId = 30102;
        private const int UIA_IsTextEditPatternAvailablePropertyId = 30149;

        // UIA3 ControlType IDs
        private const int UIA_ButtonControlTypeId = 50000;
        private const int UIA_CheckBoxControlTypeId = 50002;
        private const int UIA_ComboBoxControlTypeId = 50003;
        private const int UIA_EditControlTypeId = 50004;
        private const int UIA_HyperlinkControlTypeId = 50005;
        private const int UIA_ImageControlTypeId = 50006;
        private const int UIA_ListItemControlTypeId = 50007;
        private const int UIA_ListControlTypeId = 50008;
        private const int UIA_MenuControlTypeId = 50009;
        private const int UIA_MenuBarControlTypeId = 50010;
        private const int UIA_MenuItemControlTypeId = 50011;
        private const int UIA_RadioButtonControlTypeId = 50013;
        private const int UIA_ScrollBarControlTypeId = 50014;
        private const int UIA_SliderControlTypeId = 50015;
        private const int UIA_SpinnerControlTypeId = 50016;
        private const int UIA_TabControlTypeId = 50018;
        private const int UIA_TabItemControlTypeId = 50019;
        private const int UIA_TextControlTypeId = 50020;
        private const int UIA_ToolBarControlTypeId = 50021;
        private const int UIA_TreeControlTypeId = 50023;
        private const int UIA_TreeItemControlTypeId = 50024;
        private const int UIA_CustomControlTypeId = 50025;
        private const int UIA_GroupControlTypeId = 50026;
        private const int UIA_DataGridControlTypeId = 50028;
        private const int UIA_DataItemControlTypeId = 50029;
        private const int UIA_DocumentControlTypeId = 50030;
        private const int UIA_WindowControlTypeId = 50032;
        private const int UIA_PaneControlTypeId = 50033;
        private const int UIA_HeaderControlTypeId = 50034;
        private const int UIA_HeaderItemControlTypeId = 50035;
        private const int UIA_TableControlTypeId = 50036;
        private const int UIA_TitleBarControlTypeId = 50037;

        private static readonly Guid CLSID_CUIAutomation8 = new Guid("e22ad333-b25f-460c-83d0-0581107395c9");
        private static readonly Guid CLSID_CUIAutomation = new Guid("ff48dba4-60ef-4201-aa87-54103eef594e");

        private static readonly object _uiaLock = new object();
        private static IUIAutomation _uiaInstance;

        [ComImport]
        [Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomation
        {
            void _Slot0_CompareElements();
            void _Slot1_CompareRuntimeIds();
            void _Slot2_GetRootElement();
            void _Slot3_ElementFromHandle();
            void _Slot4_ElementFromPoint();

            [PreserveSig]
            int GetFocusedElement([Out, MarshalAs(UnmanagedType.Interface)] out IUIAutomationElement element);

            void _Slot6_GetRootElementBuildCache();
            void _Slot7_ElementFromHandleBuildCache();
            void _Slot8_ElementFromPointBuildCache();
            void _Slot9_GetFocusedElementBuildCache();
            void _Slot10_CreateTreeWalker();

            [PreserveSig]
            int get_ControlViewWalker([Out, MarshalAs(UnmanagedType.Interface)] out IUIAutomationTreeWalker walker);
        }

        [ComImport]
        [Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomationElement
        {
            void _Slot0_SetFocus();
            void _Slot1_GetRuntimeId();
            void _Slot2_FindFirst();
            void _Slot3_FindAll();
            void _Slot4_FindFirstBuildCache();
            void _Slot5_FindAllBuildCache();
            void _Slot6_BuildUpdatedCache();

            [PreserveSig]
            int GetCurrentPropertyValue(int propertyId, [MarshalAs(UnmanagedType.Struct)] out object retVal);
        }

        [ComImport]
        [Guid("4042c624-389c-4afc-a630-9df854a541fc")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomationTreeWalker
        {
            [PreserveSig]
            int GetParentElement(
                [In, MarshalAs(UnmanagedType.Interface)] IUIAutomationElement element,
                [Out, MarshalAs(UnmanagedType.Interface)] out IUIAutomationElement parent);
        }

        private static IUIAutomation GetUia()
        {
            if (_uiaInstance != null) return _uiaInstance;
            lock (_uiaLock)
            {
                if (_uiaInstance != null) return _uiaInstance;
                try
                {
                    Type t = Type.GetTypeFromCLSID(CLSID_CUIAutomation8);
                    if (t != null)
                    {
                        _uiaInstance = (IUIAutomation)Activator.CreateInstance(t);
                        return _uiaInstance;
                    }
                }
                catch { }

                try
                {
                    Type t = Type.GetTypeFromCLSID(CLSID_CUIAutomation);
                    if (t != null)
                    {
                        _uiaInstance = (IUIAutomation)Activator.CreateInstance(t);
                    }
                }
                catch { }

                return _uiaInstance;
            }
        }

        /// <summary>
        /// Asynchronously checks whether the focused control inside fgHwnd is an editable text input box.
        /// Runs on an MTA thread pool thread with a short timeout so it never stalls the UI or keyboard hook.
        /// </summary>
        public static async Task<bool> IsEditableFocusAsync(IntPtr fgHwnd, int timeoutMs)
        {
            if (fgHwnd == IntPtr.Zero) return false;

            // Layer 0 + Layer 1 fast path (safe, microsecond Win32 calls)
            bool hasCaret;
            EditableVerdict fast = TryWin32FastCheck(fgHwnd, out hasCaret);
            if (fast == EditableVerdict.Editable) return true;
            if (fast == EditableVerdict.ReadOnly) return false;

            // Layer 2: UIA3 inspection on MTA thread with timeout guard
            Task<bool> uiaTask = Task.Run(delegate
            {
                return CheckViaUia3(hasCaret);
            });

            Task completed = await Task.WhenAny(uiaTask, Task.Delay(timeoutMs)).ConfigureAwait(false);
            if (completed == uiaTask)
            {
                try
                {
                    return await uiaTask.ConfigureAwait(false);
                }
                catch
                {
                    return false;
                }
            }

            // Timeout: avoid false popups on unresponsive windows
            return false;
        }

        /// <summary>
        /// Synchronous helper primarily for unit/diagnostic verification.
        /// </summary>
        public static bool IsEditableFocusSync(IntPtr fgHwnd)
        {
            if (fgHwnd == IntPtr.Zero) return false;
            bool hasCaret;
            EditableVerdict fast = TryWin32FastCheck(fgHwnd, out hasCaret);
            if (fast == EditableVerdict.Editable) return true;
            if (fast == EditableVerdict.ReadOnly) return false;
            return CheckViaUia3(hasCaret);
        }

        private static EditableVerdict TryWin32FastCheck(IntPtr fgHwnd, out bool hasCaret)
        {
            hasCaret = false;

            string fgCls = NativeWin32.GetWindowClassName(fgHwnd);
            if (fgCls == "Progman" || fgCls == "WorkerW"
                || fgCls == "Shell_TrayWnd" || fgCls == "Shell_SecondaryTrayWnd")
            {
                return EditableVerdict.ReadOnly;
            }

            uint pid;
            uint tid = NativeWin32.GetWindowThreadProcessId(fgHwnd, out pid);
            if (tid == 0) return EditableVerdict.Unknown;

            NativeWin32.GUITHREADINFO info = new NativeWin32.GUITHREADINFO();
            info.cbSize = Marshal.SizeOf(typeof(NativeWin32.GUITHREADINFO));
            if (!NativeWin32.GetGUIThreadInfo(tid, ref info))
            {
                return EditableVerdict.Unknown;
            }

            if (info.hwndCaret != IntPtr.Zero && (info.rcCaret.Bottom - info.rcCaret.Top) > 0)
            {
                hasCaret = true;
            }

            if (info.hwndFocus != IntPtr.Zero)
            {
                string focusCls = NativeWin32.GetWindowClassName(info.hwndFocus);

                // Explorer file list / tree view -> definitely not an input box
                if ((fgCls == "CabinetWClass" || fgCls == "ExploreWClass")
                    && (focusCls == "DirectUIHWND" || focusCls == "SysListView32" || focusCls == "SysTreeView32"))
                {
                    return EditableVerdict.ReadOnly;
                }

                if (IsClassicWin32EditClass(focusCls))
                {
                    long style = NativeWin32.GetWindowStyle(info.hwndFocus);
                    if ((style & NativeWin32.ES_PASSWORD) != 0)
                    {
                        return EditableVerdict.ReadOnly;
                    }
                    if ((style & NativeWin32.ES_READONLY) != 0)
                    {
                        return EditableVerdict.ReadOnly;
                    }
                    return EditableVerdict.Editable;
                }
            }

            return EditableVerdict.Unknown;
        }

        private static bool IsClassicWin32EditClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return false;
            if (string.Equals(cls, "Edit", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(cls, "RichEdit", StringComparison.OrdinalIgnoreCase)) return true;
            if (cls.StartsWith("RichEdit20", StringComparison.OrdinalIgnoreCase)) return true;
            if (cls.StartsWith("RichEdit50", StringComparison.OrdinalIgnoreCase)) return true;
            if (cls.StartsWith("RICHEDIT60", StringComparison.OrdinalIgnoreCase)) return true;
            if (cls.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase)) return true;
            if (cls.StartsWith("WindowsForms10.RichEdit", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(cls, "TEdit", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(cls, "TMemo", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(cls, "TCustomEdit", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool CheckViaUia3(bool hasCaret)
        {
            IUIAutomation uia = GetUia();
            if (uia == null)
            {
                return hasCaret;
            }

            IUIAutomationElement focused = null;
            IUIAutomationTreeWalker walker = null;
            try
            {
                int hr = uia.GetFocusedElement(out focused);
                if (hr != 0 || focused == null)
                {
                    return hasCaret;
                }

                EditableVerdict v = EvaluateElement(focused);
                if (v == EditableVerdict.Editable) return true;
                if (v == EditableVerdict.ReadOnly) return false;

                // Focused element was an ambiguous inner node (e.g., Text/Group/Custom/Pane inside contenteditable).
                // Walk up at most 6 ancestors to see if it lives inside an editable container.
                hr = uia.get_ControlViewWalker(out walker);
                if (hr == 0 && walker != null)
                {
                    IUIAutomationElement current = focused;
                    bool releaseCurrent = false;
                    try
                    {
                        for (int depth = 0; depth < 6; depth++)
                        {
                            IUIAutomationElement parent = null;
                            int phr = walker.GetParentElement(current, out parent);
                            if (releaseCurrent && current != null)
                            {
                                SafeRelease(current);
                            }
                            current = parent;
                            releaseCurrent = (current != null);

                            if (phr != 0 || current == null)
                            {
                                break;
                            }

                            EditableVerdict pv = EvaluateElement(current);
                            if (pv == EditableVerdict.Editable) return true;
                            if (pv == EditableVerdict.ReadOnly) return false;
                        }
                    }
                    finally
                    {
                        if (releaseCurrent && current != null)
                        {
                            SafeRelease(current);
                        }
                    }
                }

                // Fallback for custom-drawn apps that expose only opaque Pane/Custom nodes with a real Win32 caret
                return hasCaret;
            }
            catch
            {
                return false;
            }
            finally
            {
                SafeRelease(walker);
                SafeRelease(focused);
            }
        }

        private static EditableVerdict EvaluateElement(IUIAutomationElement el)
        {
            // Never trigger inside password fields or disabled controls
            if (GetBoolProp(el, UIA_IsPasswordPropertyId, false))
            {
                return EditableVerdict.ReadOnly;
            }
            if (!GetBoolProp(el, UIA_IsEnabledPropertyId, true))
            {
                return EditableVerdict.ReadOnly;
            }

            int controlType = GetIntProp(el, UIA_ControlTypePropertyId, 0);
            bool hasValue = GetBoolProp(el, UIA_IsValuePatternAvailablePropertyId, false);
            bool valueReadOnly = GetBoolProp(el, UIA_ValueIsReadOnlyPropertyId, false);
            bool hasTextEdit = GetBoolProp(el, UIA_IsTextEditPatternAvailablePropertyId, false);
            string ariaRole = (GetStringProp(el, UIA_AriaRolePropertyId) ?? "").Trim().ToLowerInvariant();
            string ariaProps = (GetStringProp(el, UIA_AriaPropertiesPropertyId) ?? "").ToLowerInvariant();
            string className = GetStringProp(el, UIA_ClassNamePropertyId) ?? "";

            if (className == "#32769")
            {
                return EditableVerdict.ReadOnly;
            }

            bool ariaReadOnly = ariaProps.IndexOf("readonly=true", StringComparison.Ordinal) >= 0;
            bool isInputAriaRole = ariaRole == "textbox" || ariaRole == "searchbox" || ariaRole == "combobox";

            // 1. Edit control (HTML <input>/<textarea>, WinUI/WPF/Win32 TextBox, Electron/Monaco inputs)
            if (controlType == UIA_EditControlTypeId)
            {
                if (ariaReadOnly) return EditableVerdict.ReadOnly;
                if (hasValue && valueReadOnly) return EditableVerdict.ReadOnly;
                return EditableVerdict.Editable;
            }

            // 2. Editable ComboBox
            if (controlType == UIA_ComboBoxControlTypeId)
            {
                if (hasValue && !valueReadOnly && !ariaReadOnly)
                {
                    return EditableVerdict.Editable;
                }
                return EditableVerdict.ReadOnly;
            }

            // 3. Document control (CRITICAL: separates normal web pages / PDFs from editable rich-text editors)
            if (controlType == UIA_DocumentControlTypeId)
            {
                if (ariaReadOnly) return EditableVerdict.ReadOnly;

                // Editable rich-text web input with explicit ARIA textbox role
                if (isInputAriaRole)
                {
                    if (hasValue && valueReadOnly) return EditableVerdict.ReadOnly;
                    return EditableVerdict.Editable;
                }

                // Editable document exposing writable ValuePattern (e.g. certain rich-text boxes)
                if (hasValue && !valueReadOnly)
                {
                    return EditableVerdict.Editable;
                }

                // Editable rich-text editor exposing TextEditPattern (Chromium contenteditable, Win11 Notepad RichEditD2DPT)
                // Normal web pages have hasValue=true & valueReadOnly=true (URL) and hasTextEdit=false.
                if (hasTextEdit && !(hasValue && valueReadOnly))
                {
                    return EditableVerdict.Editable;
                }

                // Known desktop editors whose document surface is inherently editable (Word, Win11 Notepad)
                if (string.Equals(className, "_WwG", StringComparison.Ordinal)
                    || string.Equals(className, "RichEditD2DPT", StringComparison.OrdinalIgnoreCase))
                {
                    return EditableVerdict.Editable;
                }

                // Plain web page / PDF / read-only document -> block!
                return EditableVerdict.ReadOnly;
            }

            // 4. Non-Edit elements explicitly declaring editable ARIA role or TextEditPattern
            if (isInputAriaRole && !ariaReadOnly && !(hasValue && valueReadOnly))
            {
                return EditableVerdict.Editable;
            }
            if (hasTextEdit && !ariaReadOnly && !(hasValue && valueReadOnly))
            {
                return EditableVerdict.Editable;
            }

            // 5. Clearly non-editable UI controls (stop ancestor walk)
            if (IsDefinitelyNonEditableControlType(controlType))
            {
                return EditableVerdict.ReadOnly;
            }

            // 6. Ambiguous inner container/text node (Text, Group, Custom, Pane) -> inspect parent
            if (controlType == UIA_TextControlTypeId
                || controlType == UIA_GroupControlTypeId
                || controlType == UIA_CustomControlTypeId
                || controlType == UIA_PaneControlTypeId)
            {
                return EditableVerdict.Unknown;
            }

            return EditableVerdict.ReadOnly;
        }

        private static bool IsDefinitelyNonEditableControlType(int ct)
        {
            return ct == UIA_WindowControlTypeId
                || ct == UIA_ButtonControlTypeId
                || ct == UIA_CheckBoxControlTypeId
                || ct == UIA_HyperlinkControlTypeId
                || ct == UIA_ImageControlTypeId
                || ct == UIA_ListItemControlTypeId
                || ct == UIA_ListControlTypeId
                || ct == UIA_MenuControlTypeId
                || ct == UIA_MenuBarControlTypeId
                || ct == UIA_MenuItemControlTypeId
                || ct == UIA_RadioButtonControlTypeId
                || ct == UIA_ScrollBarControlTypeId
                || ct == UIA_SliderControlTypeId
                || ct == UIA_SpinnerControlTypeId
                || ct == UIA_TabControlTypeId
                || ct == UIA_TabItemControlTypeId
                || ct == UIA_ToolBarControlTypeId
                || ct == UIA_TreeControlTypeId
                || ct == UIA_TreeItemControlTypeId
                || ct == UIA_DataGridControlTypeId
                || ct == UIA_DataItemControlTypeId
                || ct == UIA_HeaderControlTypeId
                || ct == UIA_HeaderItemControlTypeId
                || ct == UIA_TableControlTypeId
                || ct == UIA_TitleBarControlTypeId;
        }

        private static int GetIntProp(IUIAutomationElement el, int propId, int fallback)
        {
            try
            {
                object val;
                if (el.GetCurrentPropertyValue(propId, out val) == 0 && val is int)
                {
                    return (int)val;
                }
            }
            catch { }
            return fallback;
        }

        private static bool GetBoolProp(IUIAutomationElement el, int propId, bool fallback)
        {
            try
            {
                object val;
                if (el.GetCurrentPropertyValue(propId, out val) == 0 && val is bool)
                {
                    return (bool)val;
                }
            }
            catch { }
            return fallback;
        }

        private static string GetStringProp(IUIAutomationElement el, int propId)
        {
            try
            {
                object val;
                if (el.GetCurrentPropertyValue(propId, out val) == 0 && val is string)
                {
                    return (string)val;
                }
            }
            catch { }
            return null;
        }

        private static void SafeRelease(object comObj)
        {
            if (comObj != null && Marshal.IsComObject(comObj))
            {
                try { Marshal.ReleaseComObject(comObj); } catch { }
            }
        }
    }
}
