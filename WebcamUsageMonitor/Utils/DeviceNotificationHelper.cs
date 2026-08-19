// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

using System.Runtime.InteropServices;

namespace WebcamUsageMonitor.Utils
{
    /// <summary>
    /// Registra a janela de mensagens do aplicativo para receber notificações do Windows
    /// (WM_DEVICECHANGE) quando um dispositivo de captura de vídeo (webcam) é conectado
    /// ou removido, e expõe as constantes de WM_POWERBROADCAST usadas para detectar
    /// suspensão/retorno de suspensão do sistema.
    ///
    /// JUSTIFICATIVA TÉCNICA E LIMITAÇÃO:
    /// O ConsentStore (usado em CameraMonitor.cs) reflete o uso por APLICATIVO, não por
    /// DISPOSITIVO — ou seja, ele já funciona corretamente independentemente de qual
    /// câmera física está conectada, de haver múltiplas webcams, ou de o dispositivo ser
    /// trocado a quente. Por isso, o app NÃO depende destas notificações para detectar
    /// uso; elas são usadas apenas como reforço defensivo, disparando uma nova leitura
    /// do registro (CameraMonitor.ForceRescan) nestes casos:
    ///   - Retorno da suspensão do sistema (PBT_APMRESUMESUSPEND / PBT_APMRESUMEAUTOMATIC):
    ///     garante que nenhuma transição ocorrida durante o sono seja perdida.
    ///   - Chegada/remoção de dispositivo de captura de vídeo (DBT_DEVICEARRIVAL /
    ///     DBT_DEVICEREMOVECOMPLETE, filtrado pela classe de interface de câmera):
    ///     apenas para log/diagnóstico e para forçar uma nova leitura defensiva.
    ///
    /// Referência oficial:
    /// https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerdevicenotificationw
    /// https://learn.microsoft.com/windows/win32/devio/device-events
    /// </summary>
    internal static class DeviceNotificationHelper
    {
        // GUID da classe de interface de dispositivo "Image" / captura de vídeo (webcams).
        // Documentado em Windows Driver Kit (ksmedia.h): KSCATEGORY_VIDEO_CAMERA.
        public static readonly Guid KSCATEGORY_VIDEO_CAMERA = new("E5323777-F976-4f5b-9B55-B94699C46E44");

        public const int WM_DEVICECHANGE = 0x0219;
        public const int DBT_DEVICEARRIVAL = 0x8000;
        public const int DBT_DEVICEREMOVECOMPLETE = 0x8004;
        public const int DBT_DEVTYP_DEVICEINTERFACE = 0x00000005;
        private const int DEVICE_NOTIFY_WINDOW_HANDLE = 0x00000000;
        private const int DEVICE_NOTIFY_ALL_INTERFACE_CLASSES = 0x00000004;

        public const int WM_POWERBROADCAST = 0x0218;
        public const int PBT_APMSUSPEND = 0x0004;
        public const int PBT_APMRESUMESUSPEND = 0x0007;
        public const int PBT_APMRESUMEAUTOMATIC = 0x0012;

        [StructLayout(LayoutKind.Sequential)]
        private struct DEV_BROADCAST_DEVICEINTERFACE
        {
            public int dbcc_size;
            public int dbcc_devicetype;
            public int dbcc_reserved;
            public Guid dbcc_classguid;
            public short dbcc_name;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr RegisterDeviceNotification(IntPtr hRecipient, IntPtr notificationFilter, int flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnregisterDeviceNotification(IntPtr handle);

        /// <summary>
        /// Registra a janela informada para receber WM_DEVICECHANGE quando qualquer
        /// dispositivo de captura de vídeo for conectado/removido. Retorna o handle de
        /// notificação, que deve ser liberado com <see cref="Unregister"/>.
        /// </summary>
        public static IntPtr RegisterForVideoCaptureDevices(IntPtr windowHandle)
        {
            var filter = new DEV_BROADCAST_DEVICEINTERFACE
            {
                dbcc_devicetype = DBT_DEVTYP_DEVICEINTERFACE,
                dbcc_classguid = KSCATEGORY_VIDEO_CAMERA
            };
            filter.dbcc_size = Marshal.SizeOf<DEV_BROADCAST_DEVICEINTERFACE>();

            IntPtr buffer = Marshal.AllocHGlobal(filter.dbcc_size);
            try
            {
                Marshal.StructureToPtr(filter, buffer, false);
                return RegisterDeviceNotification(windowHandle, buffer, DEVICE_NOTIFY_WINDOW_HANDLE);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        public static void Unregister(IntPtr notificationHandle)
        {
            if (notificationHandle != IntPtr.Zero)
                UnregisterDeviceNotification(notificationHandle);
        }
    }
}
