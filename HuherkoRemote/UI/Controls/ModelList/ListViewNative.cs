// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows.Forms;

namespace HuherkoRemote.UI.Controls.ModelList
{
    /// <summary>The parts of the Windows list view that Windows Forms does not offer.</summary>
    [SupportedOSPlatform("windows")]
    internal static class ListViewNative
    {
        internal const int WM_PAINT = 0x000F;
        internal const int WM_CONTEXTMENU = 0x007B;
        internal const int WM_HSCROLL = 0x0114;
        internal const int WM_VSCROLL = 0x0115;
        internal const int WM_LBUTTONDOWN = 0x0201;
        internal const int WM_LBUTTONDBLCLK = 0x0203;
        internal const int WM_RBUTTONDOWN = 0x0204;
        internal const int WM_MOUSEWHEEL = 0x020A;
        internal const int WM_REFLECT_NOTIFY = 0x204E;

        internal const int NM_CUSTOMDRAW = -12;
        internal const int CDDS_PREPAINT = 1;
        internal const int CDDS_POSTPAINT = 2;
        internal const int CDRF_NOTIFYPOSTPAINT = 0x10;

        private const int LVM_SCROLL = 0x1014;
        private const int LVM_GETHEADER = 0x101F;
        private const int LVM_GETCOUNTPERPAGE = 0x1028;
        private const int LVM_GETTOOLTIPS = 0x104E;
        private const int HDM_HITTEST = 0x1206;
        private const int HDM_GETITEM = 0x120B;
        private const int HDM_SETITEM = 0x120C;
        private const int TTM_ACTIVATE = 0x0401;

        private const int HDI_FORMAT = 4;
        private const int HDF_SORTDOWN = 0x200;
        private const int HDF_SORTUP = 0x400;
        private const int ILD_TRANSPARENT = 1;
        private const int ILD_BLEND50 = 4;
        private const int SB_VERT = 1;

        [StructLayout(LayoutKind.Sequential)]
        internal struct NMHDR
        {
            public IntPtr hwndFrom;
            public IntPtr idFrom;
            public int code;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct NMCUSTOMDRAW
        {
            public NMHDR hdr;
            public int dwDrawStage;
            public IntPtr hdc;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HDHITTESTINFO
        {
            public int x;
            public int y;
            public int flags;
            public int iItem;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HDITEM
        {
            public int mask;
            public int cxy;
            public IntPtr pszText;
            public IntPtr hbm;
            public int cchTextMax;
            public int fmt;
            public IntPtr lParam;
            public int iImage;
            public int iOrder;
            public int type;
            public IntPtr pvFilter;
            public int state;
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, ref HDHITTESTINFO info);

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, ref HDITEM item);

        [DllImport("user32.dll")]
        private static extern int GetScrollPos(IntPtr window, int bar);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ScreenToClient(IntPtr window, ref Point point);

        [DllImport("comctl32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ImageList_Draw(IntPtr imageList, int index, IntPtr hdc, int x, int y, int style);

        internal static void Scroll(ListView list, int pixels) => SendMessage(list.Handle, LVM_SCROLL, IntPtr.Zero, (IntPtr)pixels);

        /// <summary>In pixels when groups are shown, in rows otherwise.</summary>
        internal static int VerticalScrollPosition(ListView list) => GetScrollPos(list.Handle, SB_VERT);

        internal static int CountPerPage(ListView list) => (int)SendMessage(list.Handle, LVM_GETCOUNTPERPAGE, IntPtr.Zero, IntPtr.Zero);

        internal static IntPtr HeaderHandle(ListView list) => SendMessage(list.Handle, LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero);

        /// <summary>Turns the tooltip on or off that Windows shows for text that is cut off.</summary>
        internal static void ActivateOwnToolTip(ListView list, bool active)
        {
            IntPtr toolTip = SendMessage(list.Handle, LVM_GETTOOLTIPS, IntPtr.Zero, IntPtr.Zero);
            if (toolTip != IntPtr.Zero)
                SendMessage(toolTip, TTM_ACTIVATE, active ? (IntPtr)1 : IntPtr.Zero, IntPtr.Zero);
        }

        /// <summary>The column of the header at a point of the screen, or -1.</summary>
        internal static int HeaderColumnAt(IntPtr header, Point point)
        {
            // The header moves when the list scrolls, so its own coordinates are needed.
            ScreenToClient(header, ref point);
            HDHITTESTINFO info = new() { x = point.X, y = point.Y, iItem = -1 };
            SendMessage(header, HDM_HITTEST, IntPtr.Zero, ref info);
            return info.iItem;
        }

        internal static void ShowSortArrow(ListView list, int columnIndex, SortOrder order)
        {
            IntPtr header = HeaderHandle(list);
            for (int i = 0; i < list.Columns.Count; i++)
            {
                HDITEM item = new() { mask = HDI_FORMAT };
                SendMessage(header, HDM_GETITEM, (IntPtr)i, ref item);
                item.fmt &= ~(HDF_SORTDOWN | HDF_SORTUP);
                if (i == columnIndex && order != SortOrder.None)
                    item.fmt |= order == SortOrder.Ascending ? HDF_SORTUP : HDF_SORTDOWN;
                SendMessage(header, HDM_SETITEM, (IntPtr)i, ref item);
            }
        }

        /// <param name="location">Relative to the device context, which does not know the transformation of <paramref name="graphics"/>.</param>
        internal static void DrawImage(Graphics graphics, ImageList images, int index, Point location, bool selected)
        {
            IntPtr hdc = graphics.GetHdc();
            try
            {
                ImageList_Draw(images.Handle, index, hdc, location.X, location.Y, selected ? ILD_TRANSPARENT | ILD_BLEND50 : ILD_TRANSPARENT);
            }
            finally
            {
                graphics.ReleaseHdc(hdc);
            }
        }
    }
}
