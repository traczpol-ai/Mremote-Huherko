// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

namespace HuherkoRemote.Credential.Personal
{
    /// <param name="Suggested">What the boxes contain at first</param>
    /// <param name="CanRemember">Whether the user can choose to have the login remembered</param>
    /// <param name="Help">Where the login goes</param>
    internal sealed record LoginQuestion(string Title, string Text, PersonalLogin Suggested, bool CanRemember, string Help);

    internal sealed record LoginAnswer(PersonalLogin Login, bool Remember);

    internal enum DestinationAnswer
    {
        Cancel,
        OtherLogin,
        Send
    }

    /// <summary>The questions to the user. Replaced by tests.</summary>
    internal interface ILoginPrompt
    {
        /// <returns>Null if the user does not want to go on.</returns>
        LoginAnswer Ask(LoginQuestion question);

        /// <summary>Asks before a remembered login goes to a server that it was not sent to before.</summary>
        DestinationAnswer Confirm(string connection, string destination, string login);
    }
}
