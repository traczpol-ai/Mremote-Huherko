using System.Collections.Generic;

namespace HuherkoRemote.UI.Controls
{
    /// <summary>
    /// The commands sent so far, to go through with the arrow keys as in a shell: up starts at the
    /// newest one, and down after the newest one leads back to an empty line.
    /// </summary>
    internal class CommandHistory(int maximumLength)
    {
        private readonly List<string> _commands = [];

        // The position after the newest command is the empty line.
        private int _position;

        internal void Add(string command)
        {
            _commands.Add(command);
            if (_commands.Count > maximumLength) _commands.RemoveAt(0);
            _position = _commands.Count;
        }

        /// <summary>The next older command, or null when there is none.</summary>
        internal string Previous() => _position > 0 ? _commands[--_position] : null;

        /// <summary>The next newer command, an empty line after the newest, or null when already there.</summary>
        internal string Next()
        {
            if (_position >= _commands.Count) return null;
            _position++;
            return _position < _commands.Count ? _commands[_position] : string.Empty;
        }
    }
}
