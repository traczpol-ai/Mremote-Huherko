// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools;

namespace HuherkoRemote.UI.Controls
{
    /// <summary>
    /// Lets the user choose a container of an Active Directory domain. The content of a container is read when it is
    /// expanded for the first time.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class HuherkoAdTree : UserControl
    {
        private readonly IDirectoryContainerReader _reader;
        private readonly ImageList _images = new() { ColorDepth = ColorDepth.Depth32Bit };
        private readonly TreeView _tree;

        public HuherkoAdTree() : this(new ActiveDirectoryContainerReader())
        {
        }

        internal HuherkoAdTree(IDirectoryContainerReader reader)
        {
            _reader = reader;
            _images.ImageSize = new DisplayProperties().ScaleSize(new Size(16, 16));
            _images.Images.Add(Properties.Resources.FolderClosed_16x);
            _tree = new TreeView
            {
                AccessibleName = Language.ActiveDirectory,
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Fill,
                HideSelection = false,
                ImageList = _images
            };
            _tree.BeforeExpand += (_, e) => e.Cancel = !LoadChildren(e.Node);
            _tree.AfterSelect += (_, e) => ChangeAdPath(PathOf(e.Node));
            Controls.Add(_tree);

            BackColor = SystemColors.Window;
            ForeColor = SystemColors.WindowText;
        }

        /// <summary>The ADSI path of the selected container, or null.</summary>
        [Browsable(false)]
        public string AdPath { get; private set; }

        public event EventHandler AdPathChanged;

        /// <summary>Shows a domain. An empty name stands for the domain of the signed-in user.</summary>
        public void LoadDomain(string domain)
        {
            _tree.Nodes.Clear();
            ChangeAdPath(null);

            if (Read(() => _reader.GetRoot(domain)) is not { } root) return;
            TreeNode node = CreateNode(root);
            _tree.Nodes.Add(node);
            node.Expand();
        }

        protected override void OnBackColorChanged(EventArgs e)
        {
            base.OnBackColorChanged(e);
            _tree.BackColor = BackColor;
        }

        protected override void OnForeColorChanged(EventArgs e)
        {
            base.OnForeColorChanged(e);
            _tree.ForeColor = ForeColor;
            _tree.LineColor = ForeColor;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _images.Dispose();
            base.Dispose(disposing);
        }

        private static string PathOf(TreeNode node) => (node?.Tag as DirectoryContainer)?.Path;

        /// <summary>A node has an empty node below it until its content is read, so that it can be expanded.</summary>
        private static TreeNode CreateNode(DirectoryContainer container) =>
            new(container.Name, [new TreeNode()]) { Tag = container };

        /// <returns>False if the content could not be read. The next attempt to expand the node tries again.</returns>
        private bool LoadChildren(TreeNode node)
        {
            bool isLoaded = node.Nodes.Cast<TreeNode>().All(child => child.Tag != null);
            if (isLoaded) return true;

            IReadOnlyList<DirectoryContainer> children = Read(() => _reader.GetChildren(PathOf(node)));
            if (children == null) return false;

            node.Nodes.Clear();
            node.Nodes.AddRange(children.Select(CreateNode).ToArray());
            return true;
        }

        private static T Read<T>(Func<T> read) where T : class
        {
            Cursor previous = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                return read();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage("Reading Active Directory failed.", ex);
                return null;
            }
            finally
            {
                Cursor.Current = previous;
            }
        }

        private void ChangeAdPath(string path)
        {
            if (AdPath == path) return;
            AdPath = path;
            AdPathChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
