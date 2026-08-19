// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WebcamUsageMonitor.Utils
{
    /// <summary>
    /// Declarações P/Invoke para as APIs Win32 utilizadas pelo monitor.
    ///
    /// Observação de design: a leitura/enumeração de valores de registro é feita com a
    /// API gerenciada Microsoft.Win32.RegistryKey (mais segura, sem manipulação manual de
    /// buffers). Só recorremos a P/Invoke para o que o .NET NÃO expõe:
    /// notificação de mudança de chave (RegNotifyChangeKeyValue) e identidade de app
    /// para Toasts (SetCurrentProcessExplicitAppUserModelID).
    ///
    /// Referências oficiais (Microsoft Learn):
    /// - RegNotifyChangeKeyValue: https://learn.microsoft.com/windows/win32/api/winreg/nf-winreg-regnotifychangekeyvalue
    /// - CreateEvent:             https://learn.microsoft.com/windows/win32/api/synchapi/nf-synchapi-createeventw
    /// - WaitForMultipleObjects:  https://learn.microsoft.com/windows/win32/api/synchapi/nf-synchapi-waitformultipleobjects
    /// - RegisterDeviceNotification: https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerdevicenotificationw
    /// - SetCurrentProcessExplicitAppUserModelID: https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-setcurrentprocessexplicitappusermodelid
    /// - RegistryKey.Handle (obtenção de SafeRegistryHandle a partir de uma chave gerenciada):
    ///   https://learn.microsoft.com/dotnet/api/microsoft.win32.registrykey.handle
    /// </summary>
    internal static class NativeMethods
    {
        #region Registry (advapi32.dll)

        // Filtros de notificação usados em RegNotifyChangeKeyValue.
        public const int REG_NOTIFY_CHANGE_NAME = 0x00000001;      // subchaves criadas/removidas
        public const int REG_NOTIFY_CHANGE_LAST_SET = 0x00000004;  // valor de uma chave alterado
        public const int REG_NOTIFY_THREAD_AGNOSTIC = 0x10000000;  // Win 8+: não amarra à thread que criou o evento

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern int RegNotifyChangeKeyValue(
            SafeRegistryHandle hKey,
            bool bWatchSubtree,
            int dwNotifyFilter,
            IntPtr hEvent,
            bool fAsynchronous);

        #endregion

        #region Sincronização (kernel32.dll)

        public const uint WAIT_OBJECT_0 = 0x00000000;
        public const uint INFINITE = 0xFFFFFFFF;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateEvent(
            IntPtr lpEventAttributes,
            bool bManualReset,
            bool bInitialState,
            string? lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetEvent(IntPtr hEvent);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint WaitForMultipleObjects(
            uint nCount,
            IntPtr[] lpHandles,
            bool bWaitAll,
            uint dwMilliseconds);

        #endregion

        #region Identidade da aplicação para Toasts (shell32.dll)

        // Necessário para que notificações Toast de um app "unpackaged" (sem MSIX)
        // sejam associadas corretamente a um AppUserModelID e apareçam na
        // Central de Ações do Windows.
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        #endregion
    }
}
