// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

using System.Runtime.InteropServices;

namespace WebcamUsageMonitor.Utils
{
    /// <summary>
    /// Cria (uma única vez) o atalho no Menu Iniciar com o AppUserModelID (AUMID) associado
    /// ao executável, requisito documentado pela Microsoft para que aplicativos desktop
    /// "unpackaged" (sem empacotamento MSIX) consigam disparar Toast Notifications nativas
    /// do Windows (Windows.UI.Notifications.ToastNotification).
    ///
    /// Referência oficial:
    /// "Send a local toast notification from a C# app" (seção "Unpackaged apps")
    /// https://learn.microsoft.com/windows/apps/design/shell/tiles-and-notifications/send-local-toast?tabs=uwp
    /// "Toast notifications from desktop apps" (Desktop Bridge)
    /// https://learn.microsoft.com/windows/uwp/design/shell/tiles-and-notifications/toast-desktop-apps
    ///
    /// Sem esse atalho + AUMID, o Windows pode recusar-se a exibir a notificação, ou exibi-la
    /// sem os recursos de agrupamento/identidade corretos, e nenhuma notificação persistirá na
    /// Central de Ações do Windows com o ícone/nome corretos do aplicativo.
    /// </summary>
    internal static class ShortcutHelper
    {
        public const string AppId = "Landix.WebcamUsageMonitor";

        private static string ShortcutPath =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Windows\Start Menu\Programs\Webcam Usage Monitor.lnk");

        /// <summary>
        /// Garante que o atalho exista e tenha o AUMID correto. Idempotente: só recria
        /// o atalho se ele ainda não existir.
        /// </summary>
        public static void EnsureShortcutExists()
        {
            try
            {
                if (File.Exists(ShortcutPath))
                    return;

                string exePath = Application.ExecutablePath;
                InstallShortcut(ShortcutPath, exePath, AppId);
            }
            catch (Exception ex)
            {
                // Falha na criação do atalho não deve impedir o app de funcionar;
                // apenas os toasts podem não ser exibidos.
                Logger.Log($"Falha ao criar atalho do Menu Iniciar para notificações: {ex.Message}");
            }
        }

        private static void InstallShortcut(string shortcutPath, string exePath, string appId)
        {
            var shellLink = (IShellLinkW)new CShellLink();
            shellLink.SetPath(exePath);
            shellLink.SetArguments(string.Empty);

            // Associa o AUMID via IPropertyStore (PKEY_AppUserModel_ID).
            var propertyStore = (IPropertyStore)shellLink;
            using (var variant = new PropVariant(appId))
            {
                propertyStore.SetValue(ref PropertyKeys.PKEY_AppUserModel_ID, variant);
                propertyStore.Commit();
            }

            var persistFile = (IPersistFile)shellLink;
            persistFile.Save(shortcutPath, true);

            Marshal.ReleaseComObject(shellLink);
        }

        #region Interop COM (Shell Link)

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class CShellLink { }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out][MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out][MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszName, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out][MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszDir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetArguments([Out][MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszArgs, int cch);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out][MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszIconPath, int cch, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport]
        [Guid("0000010b-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPersistFile
        {
            void GetClassID(out Guid pClassID);
            void IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
            void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
        }

        [ComImport]
        [Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            void GetCount(out uint cProps);
            void GetAt(uint iProp, out PropertyKey pkey);
            void GetValue(ref PropertyKey key, out PropVariant pv);
            void SetValue(ref PropertyKey key, PropVariant pv);
            void Commit();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            public Guid fmtid;
            public int pid;

            public PropertyKey(Guid fmtid, int pid)
            {
                this.fmtid = fmtid;
                this.pid = pid;
            }
        }

        private static class PropertyKeys
        {
            // PKEY_AppUserModel_ID — documentado em propkey.h / Microsoft Learn:
            // https://learn.microsoft.com/windows/win32/properties/props-system-appusermodel-id
            public static PropertyKey PKEY_AppUserModel_ID =
                new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);
        }

        [StructLayout(LayoutKind.Explicit)]
        private sealed class PropVariant : IDisposable
        {
            [FieldOffset(0)] private ushort vt;
            [FieldOffset(8)] private IntPtr pointerValue;

            public PropVariant(string value)
            {
                vt = 31; // VT_LPWSTR
                pointerValue = Marshal.StringToCoTaskMemUni(value);
            }

            public void Dispose()
            {
                if (pointerValue != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(pointerValue);
                    pointerValue = IntPtr.Zero;
                }
                GC.SuppressFinalize(this);
            }

            ~PropVariant() => Dispose();
        }

        #endregion
    }
}
