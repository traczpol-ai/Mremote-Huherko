using System;
using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Status;
using HuherkoRemote.Container;
using HuherkoRemote.Tree.Root;

namespace HuherkoRemote.UI
{
    [SupportedOSPlatform("windows")]
    public class StatusImageList : IDisposable
    {
        public ImageList ImageList { get; }

        public StatusImageList()
        {
            DisplayProperties display = new();

            ImageList = new ImageList
            {
                ColorDepth = ColorDepth.Depth32Bit,
                ImageSize = new Size((int)Math.Round(16 * display.ResolutionScalingFactor.Width), (int)Math.Round(16 * display.ResolutionScalingFactor.Height)),
                TransparentColor = Color.Transparent
            };

            FillImageList(ImageList);
        }

        public object ImageGetter(object rowObject)
        {
            return GetKey(rowObject as ConnectionInfo);
        }

        public Image GetImage(ConnectionInfo connectionInfo)
        {
            string key = GetKey(connectionInfo);
            return ImageList.Images.ContainsKey(key)
                ? ImageList.Images[key]
                : null;
        }

        public string GetKey(ConnectionInfo connectionInfo)
        {
            if (connectionInfo == null) return "";
            if (connectionInfo is RootPuttySessionsNodeInfo) return "PuttySessions";
            if (connectionInfo is RootNodeInfo) return "Root";
            if (connectionInfo is ContainerInfo { IsRootGroup: true }) return "Root";
            if (connectionInfo is ContainerInfo) return "Folder";

            return GetConnectionIcon(connectionInfo);
        }

        /// <summary>Gives the status of a server that there is no connection to. Null shows none.</summary>
        internal Func<ConnectionInfo, ServerStatus> StatusOf { get; set; }

        private static string BuildConnectionIconName(string icon, bool connected, ServerStatus serverStatus = ServerStatus.Unknown)
        {
            string status = connected ? "Play" : serverStatus == ServerStatus.Unknown ? "Default" : serverStatus.ToString();
            return $"Connection_{icon}_{status}";
        }

        private const string DefaultConnectionIcon = "";

        private string GetConnectionIcon(ConnectionInfo connection)
        {
            if (string.IsNullOrEmpty(connection.Icon))
            {
                return DefaultConnectionIcon;
            }

            bool connected = connection.OpenConnections.Count > 0;
            ServerStatus serverStatus = connected || StatusOf == null ? ServerStatus.Unknown : StatusOf(connection);
            string name = BuildConnectionIconName(connection.Icon, connected, serverStatus);
            if (ImageList.Images.ContainsKey(name)) return name;
            Icon image = ConnectionIcon.FromString(connection.Icon);
            if (image == null)
            {
                return DefaultConnectionIcon;
            }

            ImageList.Images.Add(BuildConnectionIconName(connection.Icon, false), image);
            ImageList.Images.Add(BuildConnectionIconName(connection.Icon, true), Overlay(image, Properties.Resources.ConnectedOverlay));
            foreach (ServerStatus status in new[] { ServerStatus.Available, ServerStatus.Unavailable })
            {
                using Bitmap mark = DrawMark(status);
                ImageList.Images.Add(BuildConnectionIconName(connection.Icon, false, status), Overlay(image, mark));
            }

            return name;
        }

        /// <summary>A dot or a cross, so that the two do not only differ in their color.</summary>
        private static Bitmap DrawMark(ServerStatus status)
        {
            Bitmap mark = new(16, 16);
            using Graphics graphics = Graphics.FromImage(mark);
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (status == ServerStatus.Available)
            {
                graphics.FillEllipse(Brushes.White, 8, 8, 8, 8);
                using SolidBrush green = new(Color.FromArgb(16, 137, 62));
                graphics.FillEllipse(green, 9, 9, 6, 6);
                return mark;
            }

            foreach ((Color color, float width) in new[] { (Color.White, 4f), (Color.FromArgb(200, 30, 30), 2f) })
            {
                using Pen pen = new(color, width);
                graphics.DrawLine(pen, 9.5f, 9.5f, 14.5f, 14.5f);
                graphics.DrawLine(pen, 14.5f, 9.5f, 9.5f, 14.5f);
            }

            return mark;
        }

        private static Bitmap Overlay(Icon background, Image foreground)
        {
            Bitmap result = new(background.ToBitmap(), new Size(16, 16));
            using (Graphics gr = Graphics.FromImage(result))
            {
                gr.DrawImage(foreground, new Rectangle(0, 0, foreground.Width, foreground.Height));
            }

            return result;
        }

        private static void FillImageList(ImageList imageList)
        {
            try
            {
                imageList.Images.Add("Root", Properties.Resources.ASPWebSite_16x);
                imageList.Images.Add("Folder", Properties.Resources.FolderClosed_16x);
                imageList.Images.Add("PuttySessions", Properties.Resources.PuttySessions);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace($"Unable to fill the image list of type {nameof(StatusImageList)}", ex);
            }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                ImageList?.Dispose();
            }
        }
    }
}