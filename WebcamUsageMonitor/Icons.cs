// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace WebcamUsageMonitor
{
    /// <summary>
    /// Gera, em tempo de execução, os ícones exibidos na bandeja do sistema — um círculo
    /// colorido simulando o LED físico de uma webcam — sem depender de nenhum arquivo
    /// .ico externo. Usa GDI+ (System.Drawing) para desenhar em um Bitmap 32x32 e converte
    /// para Icon via um HICON nativo (liberado corretamente com DestroyIcon).
    /// </summary>
    internal static class Icons
    {
        private const int Size = 32;

        private static Icon? _green;
        private static Icon? _red;
        private static Icon? _gray;

        /// <summary>🟢 Webcam livre.</summary>
        public static Icon Green => _green ??= CreateDotIcon(Color.FromArgb(46, 204, 113));

        /// <summary>🔴 Webcam em uso.</summary>
        public static Icon Red => _red ??= CreateDotIcon(Color.FromArgb(231, 76, 60));

        /// <summary>⚪ Estado desconhecido / inicializando / erro de monitoramento.</summary>
        public static Icon Gray => _gray ??= CreateDotIcon(Color.FromArgb(149, 165, 166));

        private static Icon CreateDotIcon(Color color)
        {
            using var bitmap = new Bitmap(Size, Size);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                // Corpo da câmera (um pequeno retângulo escuro estilizado) com o "LED" em destaque,
                // lembrando o indicador físico de uma webcam.
                using var bodyBrush = new SolidBrush(Color.FromArgb(60, 60, 60));
                g.FillEllipse(bodyBrush, 2, 2, Size - 4, Size - 4);

                using var ledBrush = new SolidBrush(color);
                int ledSize = Size / 2;
                int offset = (Size - ledSize) / 2;
                g.FillEllipse(ledBrush, offset, offset, ledSize, ledSize);

                using var borderPen = new Pen(Color.FromArgb(30, 30, 30), 1.5f);
                g.DrawEllipse(borderPen, 2, 2, Size - 4, Size - 4);
            }

            IntPtr hIcon = bitmap.GetHicon();
            try
            {
                // Icon.FromHandle mantém uma referência ao HICON; para não vazar o handle
                // nativo, clonamos o ícone gerenciado e destruímos o HICON original.
                using Icon temp = Icon.FromHandle(hIcon);
                return (Icon)temp.Clone();
            }
            finally
            {
                NativeIconMethods.DestroyIcon(hIcon);
            }
        }

        private static class NativeIconMethods
        {
            [DllImport("user32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool DestroyIcon(IntPtr hIcon);
        }
    }
}
