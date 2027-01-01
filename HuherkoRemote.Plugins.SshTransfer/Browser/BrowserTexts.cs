using System;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>The texts of the file browser.</summary>
/// <param name="get">Returns the text of a key in the language of the application, or the given one.</param>
internal sealed class BrowserTexts(Func<string, string, string> get)
{
    public string Title => get("SftpFiles", "SFTP Files");

    public string Connect => get("Connect", "Connect");

    public string Disconnect => get("Disconnect", "Disconnect");

    public string Host => get("Host", "Host");

    public string Port => get("Port", "Port");

    public string User => get("User", "User");

    public string Password => get("Password", "Password");

    public string FileName => get("Name", "Name");

    public string Size => get("SftpSize", "Size");

    public string Modified => get("SftpModified", "Modified");

    public string Permissions => get("SftpPermissions", "Permissions");

    public string Up => get("SftpUp", "Up");

    public string Refresh => get("SftpRefresh", "Refresh");

    public string Download => get("SftpDownload", "Download...");

    public string UploadFiles => get("SftpUploadFiles", "Upload files...");

    public string UploadFolder => get("SftpUploadFolder", "Upload folder...");

    public string NewFolder => get("NewFolder", "New Folder");

    public string Rename => get("Rename", "Rename");

    public string Delete => get("Delete", "Delete");

    public string Cancel => get("_Cancel", "Cancel");

    public string Ok => get("_Ok", "OK");

    public string NotConnected => get("SftpNotConnected", "Not connected");

    public string Connecting => get("SftpConnecting", "Connecting...");

    public string Listing => get("SftpListing", "Reading the folder...");

    public string Working => get("SftpWorking", "Working...");

    public string Cancelling => get("SftpCancelling", "Cancelling...");

    public string Cancelled => get("SftpCancelled", "Cancelled.");

    public string Items => get("SftpItems", "{0} items");

    public string Summary => get("SftpSummary", "Done: {0}, kept: {1}, failed: {2}");

    public string OperationFailed => get("SftpOperationFailed", "The SFTP operation failed.");

    public string SomeFailed => get("SftpSomeFailed", "Some files or folders were left out:");

    public string More => get("SftpMoreFailures", "... and {0} more");

    public string Busy => get("SftpBusy", "The SFTP window is busy with {0}. Cancel the operation or wait until it ends, then open the other connection again.");

    public string DownloadTo => get("SftpDownloadTo", "Folder to download to");

    public string UploadFrom => get("SftpUploadFrom", "Folder to upload");

    public string DeleteQuestion => get("SftpDeleteQuestion", "Delete these {0} items from the server? Folders are deleted with everything in them. This cannot be undone.");

    public string NewFolderName => get("SftpNewFolderName", "Name of the new folder");

    public string NewName => get("SftpNewName", "New name");

    public string OverwriteTitle => get("SftpOverwriteTitle", "The file exists already");

    public string OverwriteText => get("SftpOverwriteText", "Overwrite this file?");

    public string ExistingFile => get("SftpExistingFile", "Existing file");

    public string NewFile => get("SftpNewFile", "New file");

    public string Overwrite => get("SftpOverwrite", "Overwrite");

    public string OverwriteAll => get("SftpOverwriteAll", "Overwrite all");

    public string Skip => get("SftpSkip", "Keep");

    public string SkipAll => get("SftpSkipAll", "Keep all");

    public string UnusableNames => get("SftpUnusableNames", "{0} entries were left out, because their names are not valid");

    public string UnsafeName => get("SftpUnsafeName", "Windows cannot use this name for a file");

    public string SameName => get("SftpSameName", "another name in the folder differs only in upper and lower case");

    public string IsLink => get("SftpIsLink", "this is a link, which is not followed");

    public string LocalIsLink => get("SftpLocalIsLink", "the local folder is a link to another place");

    public string NotAFile => get("SftpNotAFile", "this is a device, a pipe or a socket");

    public string OtherKindExists => get("SftpOtherKindExists", "a file and a folder have the same name");

    public string TooDeep => get("SftpTooDeep", "the folders are nested too deep");

    public string Changed => get("SftpChanged", "it was changed or deleted on the server. Refresh the folder.");

    public string InvalidName => get("SftpInvalidName", "This name is not valid.");

    public string NameExists => get("SftpNameExists", "The name exists already.");

    public string PleaseFill => get("SftpPleaseFill", "Enter the host, the port and the user.");
}
