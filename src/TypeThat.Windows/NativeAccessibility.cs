// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Runtime.InteropServices;
using TypeThat.Core;
using Windows.Win32;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Accessibility;

namespace TypeThat.Windows
{
    internal static class NativeAccessibility
    {
        internal static int ReadFocusedAccessibleState(int[] expectedRuntimeId)
        {
            var classId = new Guid("ff48dba4-60ef-4201-aa87-54103eef594e");
            PInvoke.CoCreateInstance(classId, null!, CLSCTX.CLSCTX_INPROC_SERVER, out IUIAutomation automation).ThrowOnFailure();
            IUIAutomationElement? focused = null;
            try
            {
                focused = automation.GetFocusedElement();
                if (focused.GetCurrentPropertyValue(UIA_PROPERTY_ID.UIA_RuntimeIdPropertyId) is not int[] runtimeId ||
                    !runtimeId.AsSpan().SequenceEqual(expectedRuntimeId))
                {
                    throw new TypeThatProblemException(TypeThatProblemException.Kind.DestinationChanged);
                }

                return focused.GetCurrentPropertyValue(UIA_PROPERTY_ID.UIA_LegacyIAccessibleStatePropertyId) is int state ? state : 0;
            }
            finally
            {
                if (focused is not null)
                {
                    Marshal.ReleaseComObject(focused);
                }

                Marshal.ReleaseComObject(automation);
            }
        }

        internal static unsafe (string? Role, string? Properties) ReadFocusedAria(int[] expectedRuntimeId)
        {
            // CUIAutomation, as declared by the Windows SDK's UIAutomationClient.h.
            var classId = new Guid("ff48dba4-60ef-4201-aa87-54103eef594e");
            PInvoke.CoCreateInstance(classId, null!, CLSCTX.CLSCTX_INPROC_SERVER, out IUIAutomation automation).ThrowOnFailure();
            IUIAutomationElement? focused = null;
            try
            {
                focused = automation.GetFocusedElement();
                if (focused.GetCurrentPropertyValue(UIA_PROPERTY_ID.UIA_RuntimeIdPropertyId) is not int[] runtimeId ||
                    !runtimeId.AsSpan().SequenceEqual(expectedRuntimeId))
                {
                    throw new InvalidOperationException("The destination changed while its text capabilities were being checked.");
                }

                return (
                    focused.GetCurrentPropertyValue(UIA_PROPERTY_ID.UIA_AriaRolePropertyId) as string,
                    focused.GetCurrentPropertyValue(UIA_PROPERTY_ID.UIA_AriaPropertiesPropertyId) as string);
            }
            finally
            {
                if (focused is not null)
                {
                    Marshal.ReleaseComObject(focused);
                }

                Marshal.ReleaseComObject(automation);
            }
        }
    }
}
