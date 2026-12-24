namespace HuherkoRemote.UI.Controls
{
    partial class CredentialRecordListView
    {
        /// <summary> 
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary> 
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Component Designer generated code

        /// <summary> 
        /// Required method for Designer support - do not modify 
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.listView = new HuherkoRemote.UI.Controls.HuherkoListView();
            this.columnTitle = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.columnUsername = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.columnDomain = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.columnCredentialId = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.columnRepositoryTitle = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.columnRepositorySource = new HuherkoRemote.UI.Controls.ModelList.ModelListColumn();
            this.SuspendLayout();
            // 
            // listView
            // 
            this.listView.AllColumns.Add(this.columnTitle);
            this.listView.AllColumns.Add(this.columnUsername);
            this.listView.AllColumns.Add(this.columnDomain);
            this.listView.AllColumns.Add(this.columnCredentialId);
            this.listView.AllColumns.Add(this.columnRepositoryTitle);
            this.listView.AllColumns.Add(this.columnRepositorySource);
            this.listView.Columns.AddRange(new System.Windows.Forms.ColumnHeader[] {
            this.columnTitle,
            this.columnUsername,
            this.columnDomain,
            this.columnRepositoryTitle});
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
            this.listView.Size = new System.Drawing.Size(367, 204);
            this.listView.TabIndex = 2;
            this.listView.UseCompatibleStateImageBehavior = false;
            this.listView.UseNotifyPropertyChanged = true;
            this.listView.View = System.Windows.Forms.View.Details;
            // 
            // columnTitle
            // 
            this.columnTitle.AspectName = "";
            this.columnTitle.Groupable = false;
            this.columnTitle.Text = "Title";
            // 
            // columnUsername
            // 
            this.columnUsername.AspectName = "";
            this.columnUsername.Text = "Username";
            // 
            // columnDomain
            // 
            this.columnDomain.AspectName = "";
            this.columnDomain.Text = "Domain";
            // 
            // columnCredentialId
            // 
            this.columnCredentialId.AspectName = "";
            this.columnCredentialId.IsEditable = false;
            this.columnCredentialId.IsVisible = false;
            this.columnCredentialId.Text = "Credential ID";
            // 
            // columnRepositoryTitle
            // 
            this.columnRepositoryTitle.Text = "Repository Title";
            // 
            // columnRepositorySource
            // 
            this.columnRepositorySource.IsVisible = false;
            this.columnRepositorySource.Text = "Source";
            // 
            // CredentialRecordListView
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
            this.Controls.Add(this.listView);
            this.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
            this.Name = "CredentialRecordListView";
            this.Size = new System.Drawing.Size(367, 204);
            this.ResumeLayout(false);

        }

        #endregion

        private HuherkoListView listView;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn columnCredentialId;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn columnTitle;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn columnUsername;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn columnDomain;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn columnRepositorySource;
        private HuherkoRemote.UI.Controls.ModelList.ModelListColumn columnRepositoryTitle;
    }
}
