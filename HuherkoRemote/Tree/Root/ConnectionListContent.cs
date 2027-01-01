namespace HuherkoRemote.Tree.Root
{
    /// <summary>Whether a connections file is as it was saved.</summary>
    internal enum ConnectionListContent
    {
        /// <summary>Saved by a version or a program that does not mark its files, or not saved yet.</summary>
        NotMarked,
        Unchanged,

        /// <summary>Changed by something that did not have the master password. Its saved logins need the consent of the user.</summary>
        Changed
    }
}
