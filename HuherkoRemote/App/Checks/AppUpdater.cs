using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using HuherkoRemote.App.Info;
using HuherkoRemote.Messages;
using System.Security.Cryptography;
using System.Threading.Tasks;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using System.Runtime.Versioning;
using HuherkoRemote.Security;
#if !PORTABLE
using HuherkoRemote.Tools;

#else
using System.Windows.Forms;

#endif
// ReSharper disable ArrangeAccessorOwnerBody

namespace HuherkoRemote.App.Update
{
    [SupportedOSPlatform("windows")]
    public class AppUpdater
    {
        private const int _bufferLength = 8192;
        private WebProxy? _webProxy;
        private HttpClient _httpClient = null!; // initialized via UpdateHttpClient() called from the constructor
        private CancellationTokenSource? _changeLogCancelToken;
        private CancellationTokenSource? _getUpdateInfoCancelToken;

        #region Public Properties

        public UpdateInfo? CurrentUpdateInfo { get; private set; }

        public bool IsGetUpdateInfoRunning
        {
            get
            {
                return _getUpdateInfoCancelToken != null;
            }
        }

        private bool IsGetChangeLogRunning
        {
            get
            {
                return _changeLogCancelToken != null;
            }
        }

        #endregion

        #region Public Methods

        public AppUpdater()
        {
            SetDefaultProxySettings();
        }

        private void SetDefaultProxySettings()
        {
            bool shouldWeUseProxy = Properties.OptionsUpdatesPage.Default.UpdateUseProxy;
            string proxyAddress = Properties.OptionsUpdatesPage.Default.UpdateProxyAddress;
            int port = Properties.OptionsUpdatesPage.Default.UpdateProxyPort;
            bool useAuthentication = Properties.OptionsUpdatesPage.Default.UpdateProxyUseAuthentication;
            string username = Properties.OptionsUpdatesPage.Default.UpdateProxyAuthUser;
            string password = OptionPasswords.Unprotect(Properties.OptionsUpdatesPage.Default.UpdateProxyAuthPass);

            SetProxySettings(shouldWeUseProxy, proxyAddress, port, useAuthentication, username, password);
        }

        public void SetProxySettings(bool useProxy, string address, int port, bool useAuthentication, string username, string password)
        {
            if (useProxy && !string.IsNullOrEmpty(address))
            {
                _webProxy = port != 0 ? new WebProxy(address, port) : new WebProxy(address);
                _webProxy.Credentials = useAuthentication ? new NetworkCredential(username, password) : null;
            }
            else
            {
                _webProxy = null;
            }

            UpdateHttpClient();
        }

        public bool IsUpdateAvailable()
        {
            if (CurrentUpdateInfo == null || !CurrentUpdateInfo.IsValid)
            {
                return false;
            }

            Version? appVersion = GeneralAppInfo.GetApplicationVersion();
            // CurrentUpdateInfo.IsValid (checked above) guarantees Version and DownloadAddress are non-null
            return appVersion != null && CurrentUpdateInfo.Version! > appVersion
                   && !UpdateChannelInfo.IsOriginalProject(CurrentUpdateInfo.DownloadAddress!);
        }
        
        public async Task DownloadUpdateAsync(IProgress<int> progress)
        {
            if (IsGetUpdateInfoRunning)
            {
                _getUpdateInfoCancelToken?.Cancel();
                _getUpdateInfoCancelToken?.Dispose();
                _getUpdateInfoCancelToken = null;

                throw new InvalidOperationException("A previous call to DownloadUpdateAsync() is still in progress.");
            }

            if (CurrentUpdateInfo == null || !CurrentUpdateInfo.IsValid)
            {
                throw new InvalidOperationException("CurrentUpdateInfo is not valid. GetUpdateInfoAsync() must be called before calling DownloadUpdateAsync().");
            }
            if (!CurrentUpdateInfo.CanBeVerified) throw new InvalidOperationException(Language.UpdateNotSigned);
#if !PORTABLE
            CurrentUpdateInfo.UpdateFilePath = Path.Combine(Path.GetTempPath(), Path.ChangeExtension(Path.GetRandomFileName(), "msi"));
#else
            var sfd = new SaveFileDialog
            {
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                FileName = CurrentUpdateInfo.FileName,
                RestoreDirectory = true
            };
            if (sfd.ShowDialog() == DialogResult.OK)
            {
                CurrentUpdateInfo.UpdateFilePath = sfd.FileName;
            }
            else
            {
                return;
            }
#endif
            try
            {
                _getUpdateInfoCancelToken = new CancellationTokenSource();
                await DownloadAndVerifyAsync(_httpClient, CurrentUpdateInfo, progress, _getUpdateInfoCancelToken.Token);
            } finally{
                _getUpdateInfoCancelToken?.Dispose();
                _getUpdateInfoCancelToken = null;
            }
        }

        /// <summary>Downloads the update. A file that is not complete or not the expected one does not stay on the disk.</summary>
        internal static async Task DownloadAndVerifyAsync(HttpClient httpClient, UpdateInfo update, IProgress<int> progress, CancellationToken cancellationToken)
        {
            if (!update.CanBeVerified) throw new InvalidOperationException(Language.UpdateNotSigned);
            string path = update.UpdateFilePath ?? throw new InvalidOperationException("The update has no file to download to.");
            using HttpResponseMessage response = await httpClient.GetAsync(update.DownloadAddress, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            // From here on the file is ours. Before, there may be one of the user at the place chosen for the portable edition.
            FileStream file = new(path, FileMode.Create, FileAccess.Write, FileShare.None, _bufferLength, true);
            try
            {
                await using (file)
                    await SaveAsync(response, file, progress, cancellationToken);
                await VerifyAsync(update, path, cancellationToken);
            }
            catch
            {
                update.UpdateFilePath = null;
                DeleteRejected(path);
                throw;
            }
        }

        private static void DeleteRejected(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Runtime.MessageCollector.AddExceptionMessage($"The rejected update file '{path}' could not be deleted", ex, MessageClass.WarningMsg, logOnly: false);
            }
        }

        private static async Task SaveAsync(HttpResponseMessage response, FileStream fileStream, IProgress<int> progress, CancellationToken cancellationToken)
        {
            byte[] buffer = new byte[_bufferLength];
            // A server may leave the length out.
            long totalBytes = response.Content.Headers.ContentLength ?? 0;
            long readBytes = 0L;

            await using Stream httpStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            int bytesRead;
            while ((bytesRead = await httpStream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                readBytes += bytesRead;
                if (totalBytes > 0)
                    progress.Report((int)Math.Min(100, readBytes * 100 / totalBytes));
            }

            progress.Report(100);
        }

        private static async Task VerifyAsync(UpdateInfo update, string path, CancellationToken cancellationToken)
        {
#if !PORTABLE
            Authenticode updateAuthenticode = new(path)
            {
                RequireThumbprintMatch = true,
                ThumbprintToMatch = update.CertificateThumbprint
            };

            if (updateAuthenticode.Verify() != Authenticode.StatusValue.Verified)
            {
                if (updateAuthenticode.Status == Authenticode.StatusValue.UnhandledException)
                {
                    throw updateAuthenticode.Exception;
                }

                throw new Exception(updateAuthenticode.GetStatusMessage());
            }
#endif

            await using FileStream stream = File.OpenRead(path);
            byte[] hash = await SHA512.HashDataAsync(stream, cancellationToken);
            if (!Convert.ToHexString(hash).Equals(update.Checksum))
                throw new Exception("SHA512 Hashes didn't match!");
        }

        #endregion

        #region Private Methods

        private void UpdateHttpClient()
        {
            if (_httpClient != null)
            {
                _httpClient.Dispose();
            }

            HttpClientHandler httpClientHandler = new();
            if (_webProxy != null)
            {
                httpClientHandler.UseProxy = true;
                httpClientHandler.Proxy = _webProxy;
            }
            _httpClient = new HttpClient(httpClientHandler);
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(GeneralAppInfo.UserAgent);
        }

        public async Task GetUpdateInfoAsync()
        {
            if (!UpdateChannelInfo.IsUpdateSourceConfigured)
                throw new InvalidOperationException(Language.UpdateSourceNotConfigured);

            if (IsGetUpdateInfoRunning)
            {
                _getUpdateInfoCancelToken?.Cancel();
                _getUpdateInfoCancelToken?.Dispose();
                _getUpdateInfoCancelToken = null;
            }

            try
            {
                _getUpdateInfoCancelToken = new CancellationTokenSource();
                string updateInfo = await _httpClient.GetStringAsync(UpdateChannelInfo.GetUpdateChannelInfo(), _getUpdateInfoCancelToken.Token);
                CurrentUpdateInfo = UpdateInfo.FromString(updateInfo);
                Properties.OptionsUpdatesPage.Default.CheckForUpdatesLastCheck = DateTime.UtcNow;

                if (!Properties.OptionsUpdatesPage.Default.UpdatePending)
                {
                    Properties.OptionsUpdatesPage.Default.UpdatePending = IsUpdateAvailable();
                }
            }
            finally
            {
                _getUpdateInfoCancelToken?.Dispose();
                _getUpdateInfoCancelToken = null;
            }
        }

        public async Task<string> GetChangeLogAsync()
        {
            if (IsGetChangeLogRunning)
            {
                _changeLogCancelToken?.Cancel();
                _changeLogCancelToken?.Dispose();
                _changeLogCancelToken = null;
            }

            if (CurrentUpdateInfo == null)
                throw new InvalidOperationException("CurrentUpdateInfo is not available. GetUpdateInfoAsync() must be called before calling GetChangeLogAsync().");

            try
            {
                _changeLogCancelToken = new CancellationTokenSource();
                return await _httpClient.GetStringAsync(CurrentUpdateInfo.ChangeLogAddress, _changeLogCancelToken.Token);
            }
            finally
            {
                _changeLogCancelToken?.Dispose();
                _changeLogCancelToken = null;
            }
        }

        #endregion
    }
}