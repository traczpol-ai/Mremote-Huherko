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
            this.objectListView1 = new HuherkoRemote.UI.Controls.HuherkoListView();
            this.olvColumnTitle = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.olvColumnProvider = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.olvColumnIsLoaded = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.olvColumnSource = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.olvColumnId = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.SuspendLayout();
            // 
            // objectListView1
            // 
            this.objectListView1.AllColumns.Add(this.olvColumnTitle);
            this.objectListView1.AllColumns.Add(this.olvColumnProvider);
            this.objectListView1.AllColumns.Add(this.olvColumnIsLoaded);
            this.objectListView1.AllColumns.Add(this.olvColumnSource);
            this.objectListView1.AllColumns.Add(this.olvColumnId);
            this.objectListView1.Columns.AddRange(new System.Windows.Forms.ColumnHeader[] {
            this.olvColumnTitle,
            this.olvColumnProvider,
            this.olvColumnIsLoaded,
            this.olvColumnSource,
            this.olvColumnId});
            this.objectListView1.CopySelectionOnControlC = false;
            this.objectListView1.Cursor = System.Windows.Forms.Cursors.Default;
            this.objectListView1.DecorateLines = true;
            this.objectListView1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.objectListView1.FullRowSelect = true;
            this.objectListView1.HideSelection = false;
            this.objectListView1.Location = new System.Drawing.Point(0, 0);
            this.objectListView1.Name = "objectListView1";
            this.objectListView1.SelectAllOnControlA = false;
            this.objectListView1.ShowGroups = false;
            this.objectListView1.Size = new System.Drawing.Size(308, 171);
            this.objectListView1.TabIndex = 8;
            this.objectListView1.UseCompatibleStateImageBehavior = false;
            this.objectListView1.UseNotifyPropertyChanged = true;
            this.objectListView1.View = System.Windows.Forms.View.Details;
            // 
            // olvColumnTitle
            // 
            this.olvColumnTitle.Groupable = false;
            this.olvColumnTitle.Text = "Title";
            // 
            // olvColumnProvider
            // 
            this.olvColumnProvider.AspectName = "";
            this.olvColumnProvider.Groupable = false;
            this.olvColumnProvider.Hideable = false;
            this.olvColumnProvider.IsEditable = false;
            this.olvColumnProvider.Text = "Provider";
            // 
            // olvColumnIsLoaded
            // 
            this.olvColumnIsLoaded.IsEditable = false;
            this.olvColumnIsLoaded.Text = "Loaded";
            // 
            // olvColumnSource
            // 
            this.olvColumnSource.AspectName = "";
            this.olvColumnSource.Groupable = false;
            this.olvColumnSource.Text = "Source";
            // 
            // olvColumnId
            // 
            this.olvColumnId.Text = "ID";
            // 
            // CredentialRepositoryListView
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
            this.Controls.Add(this.objectListView1);
            this.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
            this.Name = "CredentialRepositoryListView";
            this.Size = new System.Drawing.Size(308, 171);
            this.ResumeLayout(false);

        }

        #endregion

        private HuherkoListView objectListView1;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn olvColumnProvider;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn olvColumnSource;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn olvColumnTitle;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn olvColumnId;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn olvColumnIsLoaded;
    }
}
