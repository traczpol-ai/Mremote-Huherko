using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.Tools;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.UI.Controls
{
    /// <summary>
    /// Offers the variables of external tools while the user types one in a text box (#1291).
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class VariableCompletion : IDisposable
    {
        private readonly TextBox _textBox;
        private readonly ListBox _list = new() { BorderStyle = BorderStyle.None, IntegralHeight = false };
        private readonly ToolStripControlHost _host;
        private readonly ToolStripDropDown _dropDown;

        private readonly Func<IEnumerable<string>> _userFieldNames;
        private string[] _userFields = [];

        /// <param name="userFieldNames">The names of the fields that users have defined. Null without them.</param>
        public VariableCompletion(TextBox textBox, Func<IEnumerable<string>> userFieldNames = null)
        {
            _userFieldNames = userFieldNames ?? (() => []);
            _textBox = textBox ?? throw new ArgumentNullException(nameof(textBox));
            _host = new ToolStripControlHost(_list) { AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty };
            // With AutoClose the menu would take the keys that belong to the text box
            _dropDown = new ToolStripDropDown { AutoClose = false, Padding = Padding.Empty };
            _dropDown.Items.Add(_host);

            _list.MouseClick += ListOnMouseClick;
            _list.LostFocus += OnLostFocus;
            _textBox.TextChanged += TextBoxOnTextChanged;
            _textBox.PreviewKeyDown += TextBoxOnPreviewKeyDown;
            _textBox.KeyDown += TextBoxOnKeyDown;
            _textBox.LostFocus += OnLostFocus;
        }

        internal bool IsOpen { get; private set; }

        internal IReadOnlyList<string> Offered => _list.Items.Cast<Variable>().Select(variable => variable.Name).ToList();

        internal static IReadOnlyList<string> VariableNames => Variables().Select(variable => variable.Name).ToList();

        private static Variable[] Variables() =>
        [
            new("Name", Language.Name),
            new("Hostname", Language.Hostname),
            new("Port", Language.Port),
            new("Username", Language.Username),
            new("Password", Language.Password),
            new("Domain", Language.Domain),
            new("Description", Language.Description),
            new("MacAddress", Language.MacAddress),
            new("UserField", Language.UserField)
        ];

        /// <summary>
        /// Finds the variable that is being typed in front of the caret: a percent sign that begins one, an
        /// optional - or !, and the letters, digits and underscores of a name.
        /// </summary>
        internal static bool TryFindTyped(string text, int caret, out int start, out string prefix)
        {
            prefix = "";
            start = caret - 1;
            while (start >= 0 && UserFields.IsNameCharacter(text[start])) start--;
            int nameStart = start + 1;
            if (start > 0 && text[start] is '-' or '!') start--;
            if (start < 0 || text[start] != '%') return false;

            // An even number of percent signs before it means that this one begins a variable and does not end one
            if (text.AsSpan(0, start).Count('%') % 2 != 0) return false;
            prefix = text[nameStart..caret];
            start = nameStart;
            return true;
        }

        private void TextBoxOnTextChanged(object sender, EventArgs e)
        {
            // Not when another tool is selected in the list and its text is shown
            if (_textBox.Focused) Offer();
        }

        internal void Offer()
        {
            if (_textBox.SelectionLength > 0 || !TryFindTyped(_textBox.Text, _textBox.SelectionStart, out _, out string prefix))
            {
                Close();
                return;
            }

            // The whole list is read for them, so only when the offer begins
            if (!IsOpen)
                _userFields = _userFieldNames().Except(VariableNames, StringComparer.OrdinalIgnoreCase).Distinct(StringComparer.OrdinalIgnoreCase)
                                               .Order(StringComparer.OrdinalIgnoreCase).ToArray();

            Variable[] matching = Variables().Concat(_userFields.Select(name => new Variable(name, Language.UserFields))).Where(variable => variable.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matching.Length == 0)
            {
                Close();
                return;
            }

            _list.BeginUpdate();
            _list.Items.Clear();
            _list.Items.AddRange(matching);
            _list.SelectedIndex = 0;
            _list.EndUpdate();
            Open();
        }

        private void Open()
        {
            _list.Font = _textBox.Font;
            _list.BackColor = _textBox.BackColor;
            _list.ForeColor = _textBox.ForeColor;
            int width = _list.Items.Cast<object>().Max(item => TextRenderer.MeasureText(item.ToString(), _list.Font).Width);
            _host.Size = new Size(width + SystemInformation.VerticalScrollBarWidth, _list.ItemHeight * _list.Items.Count + 4);

            Point caret = _textBox.GetPositionFromCharIndex(Math.Max(0, _textBox.SelectionStart - 1));
            _dropDown.Show(_textBox, new Point(Math.Max(0, caret.X), _textBox.Height));
            IsOpen = true;
        }

        internal void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            _dropDown.Close();
        }

        private void TextBoxOnPreviewKeyDown(object sender, PreviewKeyDownEventArgs e)
        {
            // Otherwise the window moves to the next field
            if (IsOpen && e.KeyData is Keys.Tab or Keys.Enter or Keys.Escape) e.IsInputKey = true;
        }

        private void TextBoxOnKeyDown(object sender, KeyEventArgs e)
        {
            if (HandleKey(e.KeyData)) e.SuppressKeyPress = true;
        }

        internal bool HandleKey(Keys key)
        {
            if (!IsOpen) return false;
            switch (key)
            {
                case Keys.Down:
                    _list.SelectedIndex = Math.Min(_list.Items.Count - 1, _list.SelectedIndex + 1);
                    return true;
                case Keys.Up:
                    _list.SelectedIndex = Math.Max(0, _list.SelectedIndex - 1);
                    return true;
                case Keys.Enter:
                case Keys.Tab:
                    InsertSelected();
                    return true;
                case Keys.Escape:
                    Close();
                    return true;
                case Keys.Left:
                case Keys.Right:
                case Keys.Home:
                case Keys.End:
                    Close();
                    return false;
                default:
                    return false;
            }
        }

        private void ListOnMouseClick(object sender, MouseEventArgs e)
        {
            int index = _list.IndexFromPoint(e.Location);
            if (index < 0) return;
            _list.SelectedIndex = index;
            InsertSelected();
            _textBox.Focus();
        }

        internal void InsertSelected()
        {
            Variable selected = _list.SelectedItem as Variable;
            Close();
            int caret = _textBox.SelectionStart;
            if (selected == null || !TryFindTyped(_textBox.Text, caret, out int nameStart, out _)) return;

            // SelectedText keeps the change undoable
            _textBox.Select(nameStart, caret - nameStart);
            _textBox.SelectedText = selected.Name + "%";
        }

        private void OnLostFocus(object sender, EventArgs e)
        {
            // The control that gets the focus is known only after this event
            if (IsOpen && _textBox.IsHandleCreated)
                _textBox.BeginInvoke(new Action(() =>
                {
                    if (!_textBox.Focused && !_list.Focused) Close();
                }));
        }

        public void Dispose()
        {
            _textBox.TextChanged -= TextBoxOnTextChanged;
            _textBox.PreviewKeyDown -= TextBoxOnPreviewKeyDown;
            _textBox.KeyDown -= TextBoxOnKeyDown;
            _textBox.LostFocus -= OnLostFocus;
            IsOpen = false;
            _dropDown.Dispose();
        }

        private sealed record Variable(string Name, string Description)
        {
            public override string ToString() =>
                Name.Equals(Description, StringComparison.CurrentCultureIgnoreCase) ? $"%{Name}%" : $"%{Name}% - {Description}";
        }
    }
}
