using System;
using HuherkoRemote.Connection;


namespace HuherkoRemote.Config.Putty
{
    public class PuttySessionChangedEventArgs(PuttySessionInfo? sessionChanged = null) : EventArgs
    {
        public PuttySessionInfo? Session { get; set; } = sessionChanged;
    }
}