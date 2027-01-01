namespace HuherkoRemote.Connection.Protocol.VNC
{
    /// <summary>What <see cref="VncPictureGuard.Check"/> asks for.</summary>
    internal enum VncPictureAction
    {
        None,
        AskForPicture,
        Reconnect,
        GiveUp
    }

    /// <summary>
    /// Decides when the picture of a VNC session is frozen. A remote screen without changes is not: when nothing arrives for
    /// 15 seconds, the program asks for the whole screen, and the server has to send it. A server that is gone is no matter for
    /// this class either. The connection is reported as lost after 45 seconds, before the limit here.
    /// </summary>
    /// <remarks>Counts checks and not time, so that a computer that was asleep does not look like a frozen picture.</remarks>
    internal sealed class VncPictureGuard
    {
        internal const int SecondsBetweenChecks = 5;
        internal const int ChecksUntilFrozen = 12;
        internal const int MaxReconnects = 3;

        private const int ChecksUntilAsking = 5;

        private bool _isWatching;
        private bool _hasGivenUp;
        private int _checksWithoutPicture;
        private int _checksSinceReconnect;

        /// <summary>The attempts since the session last worked for longer than it takes to find it frozen.</summary>
        internal int Reconnects { get; private set; }

        /// <summary>A part of the screen has arrived. Before the first one there is nothing that could freeze.</summary>
        internal void PictureArrived()
        {
            _isWatching = !_hasGivenUp;
            _checksWithoutPicture = 0;
            // Every new connection begins with a picture. That alone does not show that the attempt has helped.
            if (_checksSinceReconnect > ChecksUntilFrozen)
                Reconnects = 0;
        }

        internal VncPictureAction Check()
        {
            if (!_isWatching) return VncPictureAction.None;

            _checksSinceReconnect++;
            _checksWithoutPicture++;
            if (_checksWithoutPicture < ChecksUntilFrozen)
                return _checksWithoutPicture < ChecksUntilAsking ? VncPictureAction.None : VncPictureAction.AskForPicture;

            _checksWithoutPicture = 0;
            _checksSinceReconnect = 0;
            if (Reconnects == MaxReconnects)
            {
                _isWatching = false;
                _hasGivenUp = true;
                return VncPictureAction.GiveUp;
            }

            Reconnects++;
            return VncPictureAction.Reconnect;
        }
    }
}
