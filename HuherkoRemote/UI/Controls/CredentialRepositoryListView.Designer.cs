namespace HuherkoRemote.UI.Controls
{
    partial class CredentialRepositoryListView
    {
        /// <summary> 
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        #region Component Designer generated code

        /// <summary> 
        /// Required method for Designer support - do not modify 
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.listView = new HuherkoRemote.UI.Controls.HuherkoListView();
            this.columnTitle = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.columnProvider = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.columnIsLoaded = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.columnSource = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.columnId = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.SuspendLayout();
            // 
            // listView
            // 
            this.listView.AllColumns.Add(this.columnTitle);
            this.listView.AllColumns.Add(this.columnProvider);
            this.listView.AllColumns.Add(this.columnIsLoaded);
            this.listView.AllColumns.Add(this.columnSource);
            this.listView.AllColumns.Add(this.columnId);
            this.listView.Columns.AddRange(new System.Windows.Forms.ColumnHeader[] {
            this.columnTitle,
            this.columnProvider,
            this.columnIsLoaded,
            this.columnSource,
            this.columnId});
            this.listView.CopySelectionOnControlC = false;
            this.listView.Cursor = System.Windows.Forms.Cursors.Default;
            this.listView.DecorateLines = true;
            this.listView.Dock = System.Windows.Forms.DockStyle.Fill;
            this.listView.FullRowSelect = true;
            this.listView.HideSelection = false;
            this.listView.Location = new System.Drawing.Point(0, 0);
            this.listView.Name = "listView";
            this.listView.SelectAllOnControlA = false;
            this.listView.ShowGroups = false;
            this.listView.Size = new System.Drawing.Size(308, 171);
            this.listView.TabIndex = 8;
            this.listView.UseCompatibleStateImageBehavior = false;
            this.listView.UseNotifyPropertyChanged = true;
            this.listView.View = System.Windows.Forms.View.Details;
            // 
            // columnTitle
            // 
            this.columnTitle.Groupable = false;
            this.columnTitle.Text = "Title";
            // 
            // columnProvider
            // 
            this.columnProvider.AspectName = "";
            this.columnProvider.Groupable = false;
            this.columnProvider.Hideable = false;
            this.columnProvider.IsEditable = false;
            this.columnProvider.Text = "Provider";
            // 
            // columnIsLoaded
            // 
            this.columnIsLoaded.IsEditable = false;
            this.columnIsLoaded.Text = "Loaded";
            // 
            // columnSource
            // 
            this.columnSource.AspectName = "";
            this.columnSource.Groupable = false;
            this.columnSource.Text = "Source";
            // 
            // columnId
            // 
            this.columnId.Text = "ID";
            // 
            // CredentialRepositoryListView
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
            this.Controls.Add(this.listView);
            this.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
            this.Name = "CredentialRepositoryListView";
            this.Size = new System.Drawing.Size(308, 171);
            this.ResumeLayout(false);

        }

        #endregion

        private HuherkoListView listView;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn columnProvider;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn columnSource;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn columnTitle;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn columnId;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn columnIsLoaded;
    }
}
