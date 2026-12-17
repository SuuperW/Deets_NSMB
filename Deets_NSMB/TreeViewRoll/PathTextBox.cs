using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

using LibNW;

namespace Deets_NSMB
{
	class DropDownHost : ToolStripDropDown, IMessageFilter
	{
		private Control _owner;
		private Form? _ownerForm;

		public DropDownHost(Control content, Control owner)
		{
			// If AutoClose is true, it will steal focus from the owning text box.
			// Unfortunately this means we need various hacks to implement our own auto close.
			AutoClose = false;
			DoubleBuffered = true;
			ResizeRedraw = true;

			Items.Add(new ToolStripControlHost(content)
			{
				Margin = Padding.Empty,
				Padding = Padding.Empty,
				AutoSize = false
			});

			_owner = owner;
		}

		protected override void OnOpened(EventArgs e)
		{
			base.OnOpened(e);

			Application.AddMessageFilter(this);
			_ownerForm = _owner.FindForm();
			if (_ownerForm != null)
				_ownerForm.Deactivate += OwnerForm_Deactivate;
		}

		protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
		{
			Application.RemoveMessageFilter(this);
			if (_ownerForm != null)
			{
				_ownerForm.Deactivate -= OwnerForm_Deactivate;
				_ownerForm = null;
			}

			base.OnClosed(e);
		}

		// When the owner form loses focus, close the drop down.
		// But, the owner form loses focus if the user clicks on the drop down.
		// So, check if the newly focused form is this. Unfortunately we cannot do that, so instead check if said form belongs to this app.
		private void OwnerForm_Deactivate(object? sender, EventArgs e)
		{
			if (Form.ActiveForm == null)
				Close();
		}

		// Detect when the user clicks on the parent form, and close.
		private bool _mouseDown = false;
		public bool PreFilterMessage(ref Message m)
		{
			const int WM_LBUTTONDOWN = 0x0201;
			const int WM_RBUTTONDOWN = 0x0204;
			const int WM_MBUTTONDOWN = 0x0207;
			const int WM_NCLBUTTONDOWN = 0x00A1;
			const int WM_NCMOUSELEAVE = 0x02A2; // the mouse up doesn't ever happen

			if (m.Msg == WM_LBUTTONDOWN || m.Msg == WM_RBUTTONDOWN || m.Msg == WM_MBUTTONDOWN)
			{
				Point position = MousePosition;
				if (!Bounds.Contains(position) && !_owner.Focused)
					Close();
			}
			else if (m.Msg == WM_NCLBUTTONDOWN)
				_mouseDown = true;
			else if (m.Msg == WM_NCMOUSELEAVE)
			{
				if (_mouseDown)
					Close();
				_mouseDown = false;
			}

			return false;
		}

		protected override void OnMove(EventArgs e)
		{
			base.OnMove(e);
			_mouseDown = false; // No need to close the drop down on mouse up if we dragged the form.
		}
	}

	class MyTextBox : TextBox
	{
		public bool HandlesStuff = false;

		// For some reason I do not know, text boxes cannot normally see tab, enter, or escape keys.
		// This fixes that.
		protected override bool IsInputKey(Keys keyData)
		{
			return HandlesStuff || base.IsInputKey(keyData);
		}

		// Implement Ctrl+Backspace
		protected override void OnKeyDown(KeyEventArgs e)
		{
			base.OnKeyDown(e);

			if (e.Control && e.KeyCode == Keys.Back)
			{
				int pos = this.SelectionStart;
				if (this.SelectionLength > 0)
				{
					this.Text = this.Text.Remove(pos, pos + this.SelectionLength);
					this.SelectionLength = 0;
				}

				if (pos > 0)
				{
					int start = pos;

					// Skip 1 whitespace before the caret
					if (start > 0 && (char.IsWhiteSpace(this.Text[start - 1]) || this.Text[start - 1] == '.'))
						start--;
					// Skip the word itself
					while (start > 0 && !char.IsWhiteSpace(this.Text[start - 1]) && this.Text[start - 1] != '.')
						start--;

					this.Text = this.Text.Remove(start, pos - start);
					this.SelectionStart = start;
				}

				e.SuppressKeyPress = true;
			}
		}
	}

	class PathTextBox : UserControl
	{
		private FieldType _baseType;
		private Color _validColor;

		private readonly MyTextBox _textBox = new();
		private readonly ListBox _listBox = new();
		private readonly DropDownHost _dropDown;

		private List<string> _suggestions = new();

		public int MaxDisplayedSuggestions = 10;

		public override string Text { get => _textBox.Text; set => _textBox.Text = value; }

		public event Action<PathTextBox>? OnCommit;

		public PathTextBox(FieldType baseType)
		{
			_baseType = baseType;
			_validColor = _textBox.ForeColor;

			Height = _textBox.Height;
			Controls.Add(_textBox);

			_textBox.Dock = DockStyle.Fill;
			_textBox.TextChanged += BoxTextChanged;
			_textBox.KeyDown += BoxKeyDown;
			_textBox.KeyPress += BoxKeyPress;
			_textBox.Move += PositionDropDown;

			_listBox.BorderStyle = BorderStyle.None;
			_listBox.MouseClick += (s, e) => CommitSelection();
			_listBox.Width = Width;

			_dropDown = new DropDownHost(_listBox, this);
			_dropDown.VisibleChanged += (s, e) => _textBox.HandlesStuff = _dropDown.Visible;

			UpdateSuggestions(true);
		}

		public void SetType(FieldType type)
		{
			if (type != _baseType)
			{
				_baseType = type;
				CloseDropDown();
				UpdateSuggestions(true);
			}
		}

		protected override void OnLoad(EventArgs e)
		{
			base.OnLoad(e);
			Form? form = this.FindForm();
			if (form != null) // can it be null here?
				form.Move += PositionDropDown;
		}

		private void PositionDropDown(object sender, EventArgs e)
		{
			if (_dropDown.Visible)
			{
				Point p = PointToScreen(new Point(0, Height));
				_dropDown.Left = p.X;
				_dropDown.Top = p.Y;
			}
		}

		protected override void OnSizeChanged(EventArgs e)
		{
			base.OnSizeChanged(e);
			_listBox.Width = Width;
		}

		private void BoxTextChanged(object sender, EventArgs e)
		{
			if (_skipShowingSuggestions)
			{
				_skipShowingSuggestions = false;
				return;
			}
			if (!_textBox.Focused)
				return;

			UpdateSuggestions();
			DisplaySuggestions();
		}

		private void BoxKeyPress(object sender, KeyPressEventArgs e)
		{
			// This cannot be in KeyDown, because we need e.Handled to prevent typing the space.
			if ((ModifierKeys & Keys.Control) != 0)
			{
				if (e.KeyChar == ' ')
				{
					DisplaySuggestions(true);
					if (_listBox.SelectedIndex == -1 && _listBox.Items.Count > 0)
						_listBox.SelectedIndex = 0;
					e.Handled = true;
				}
			}
		}

		private void BoxKeyDown(object sender, KeyEventArgs e)
		{
			if (!_dropDown.Visible)
			{
				if (e.KeyCode == Keys.Enter)
				{
					OnCommit?.Invoke(this);
					e.SuppressKeyPress = true; // do not beep
				}
				return;
			}

			switch (e.KeyCode)
			{
				case Keys.Down:
					_listBox.SelectedIndex = Math.Min(_listBox.SelectedIndex + 1, _listBox.Items.Count - 1);
					e.Handled = true;
					break;
				case Keys.Up:
					_listBox.SelectedIndex = Math.Max(_listBox.SelectedIndex - 1, 0);
					e.Handled = true;
					break;
				case Keys.OemPeriod:
					CommitSelection();
					break;

				// You'd think we need to use e.Handled with these. But no, we need to use MyTextBox instead.
				case Keys.Enter:
				case Keys.Tab:
					if (!CommitSelection())
						CloseDropDown();
					e.SuppressKeyPress = true; // do not beep
					break;
				case Keys.Escape:
					if (_dropDown.Visible)
						CloseDropDown();
					e.SuppressKeyPress = true; // do not beep
					break;
			}
		}

		private string lastTextUpToLastDot = "";
		private void UpdateSuggestions(bool force = false)
		{
			int indexOfLast = _textBox.Text.LastIndexOf('.');
			string upTo = _textBox.Text.Substring(0, indexOfLast + 1);
			if (upTo != lastTextUpToLastDot || force)
			{
				lastTextUpToLastDot = upTo;
				string[] suggests = G.Symbols.GetSuggestions(upTo, _baseType);
				if (suggests.Length != 0)
					_textBox.ForeColor = _validColor;
				else
					_textBox.ForeColor = Color.Red;
				_suggestions = suggests.ToList();
			}
		}

		private void DisplaySuggestions(bool force = false)
		{
			int indexOfLast = _textBox.Text.LastIndexOf('.');
			string lastPart = _textBox.Text.Substring(indexOfLast + 1).ToLower();
			string? ss = (string?)_listBox.SelectedItem;

			_listBox.BeginUpdate();
			_listBox.Items.Clear();
			for (int i = 0; i < _suggestions.Count; i++)
			{
				if (_suggestions[i].ToLower().Contains(lastPart))
					_listBox.Items.Add(_suggestions[i]);
			}
			_listBox.EndUpdate();

			if (_listBox.Items.Count == 0 && !force)
			{
				CloseDropDown();
				return;
			}

			ShowDropDown();
			// Keep selected item if it's still there.
			if (ss != null && _listBox.Items.Contains(ss))
				_listBox.SelectedItem = ss;
		}

		private void ShowDropDown()
		{
			int count = Math.Min(_listBox.Items.Count, MaxDisplayedSuggestions);
			count = Math.Max(count, 1);
			int height = count * _listBox.ItemHeight + 2;

			_listBox.Height = height;

			if (!_dropDown.Visible)
			{
				Point p = PointToScreen(new Point(0, Height));
				_dropDown.Show(p);
			}
		}

		private void CloseDropDown()
		{
			if (_dropDown.Visible)
				_dropDown.Close();
		}

		private bool _skipShowingSuggestions = false;
		private bool CommitSelection()
		{
			if (_dropDown.Visible && _listBox.SelectedItem != null)
			{
				int indexOfLast = _textBox.Text.LastIndexOf('.');
				string upTo = _textBox.Text.Substring(0, indexOfLast + 1);

				_skipShowingSuggestions = true; // Don't do suggestions when we update the Text
				_textBox.Text = upTo + (string)_listBox.SelectedItem;
				_textBox.Select();
				_textBox.Select(_textBox.Text.Length, 0);

				CloseDropDown();
				return true;
			}
			return false;
		}
	}
}
