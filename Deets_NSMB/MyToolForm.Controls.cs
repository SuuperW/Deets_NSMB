using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

using BizHawk.Client.EmuHawk;

namespace Deets_NSMB
{
	internal partial class MyToolForm
	{
		private MenuStrip _mainToolStrip = null!;

		private ToolStripMenuItem _loadGhostItem = null!;
		private ToolStripMenuItem _saveGhostAsItem = null!;
		private ToolStripMenuItem _saveRunAsItem = null!;

		private Panel _mainPanel = null!;

		private InputRoll _objectsListBox = null!;
		private ContextMenuStrip _objectsContextMenu = null!;
		private ToolStripMenuItem _copyAddressItem = null!;

		private Panel _drawingPanel = null!;
		private CheckBox _drawMarioBox = null!;
		private CheckBox _drawObjectsBox = null!;
		private NumericUpDown _drawBasicWatchesBox = null!;

		private Panel _ghostPanel = null!;
		private NumericUpDown _ghostOffsetBox = null!;
		private Button _recordGhostButton = null!;

		private Button _rngButton = null!;
		private RngForm? _rngForm;

		private const string COL_ID = "id";
		private const string COL_TYPE = "type";
		private const string COL_ADDR = "address";
		private const string COL_SPAWN = "spawn frame";

		private void InitializeComponents()
		{
			this.Size = new(500, 280);

			_mainToolStrip = new();
			Controls.Add(_mainToolStrip);

			MakeFileMenu();
			MakeSettingsMenu();

			_mainPanel = new() {
				Location = new(0, _mainToolStrip.Bottom),
				Size = new(ClientSize.Width, ClientSize.Height - _mainToolStrip.Bottom),
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
			};
			Controls.Add(_mainPanel);

			InitializeObjectsPanel(_mainPanel);
			InitializeDrawingPanel(_mainPanel);
			InitializeGhostPanel(_mainPanel);

			_rngButton = new()
			{
				Location = new(5, _ghostPanel.Bottom + 8),
				Text = "RNG",
				Width = 50,
			};
			_rngButton.Click += _rngButton_Click;
			_mainPanel.Controls.Add(_rngButton);
		}

		private void MakeFileMenu()
		{
			// save+load
			ToolStripMenuItem fileMenu = new("&File");
			_mainToolStrip.Items.Add(fileMenu);
			_loadGhostItem = new("&Load ghost");
			fileMenu.DropDownItems.Add(_loadGhostItem);
			_loadGhostItem.Click += _loadGhostItem_Click;
			_saveGhostAsItem = new("&Save single level ghost as...");
			fileMenu.DropDownItems.Add(_saveGhostAsItem);
			_saveGhostAsItem.Click += _saveGhostAsItem_Click;
			_saveRunAsItem = new("&Save all levels ghost as...");
			fileMenu.DropDownItems.Add(_saveRunAsItem);
			_saveRunAsItem.Click += _saveRunAsItem_Click;
		}

		private void MakeSettingsMenu()
		{
			ToolStripMenuItem settingsMenu = new("&Settings");
			_mainToolStrip.Items.Add(settingsMenu);

			// BizHawk will add some settings
		}

		private void InitializeObjectsPanel(Panel parent)
		{
			Panel objPanel = new()
			{
				Location = new(170, 0),
				Size = new(99, 99),
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
				BorderStyle = BorderStyle.None,
			};
			objPanel.Height = parent.Height - objPanel.Top;
			objPanel.Width = parent.Width - objPanel.Left;
			parent.Controls.Add(objPanel);

			Label objLabel = new()
			{
				Text = "Objects",
				Location = new(3, 3),
				AutoSize = true,
				Padding = new(3),
			};
			objPanel.Controls.Add(objLabel);

			_objectsContextMenu = new();
			_objectsListBox = new()
			{
				Location = new(3, objLabel.Bottom + 3),
				Size = new(99, 99),
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
				Font = objLabel.Font,
				BackColor = Color.White,
				GridLines = false,
				FullRowSelect = true,
				AllowColumnResize = true,
				ContextMenuStrip = _objectsContextMenu,
			};
			_objectsListBox.Height = objPanel.Height - objPanel.Padding.Bottom - _objectsListBox.Top;
			_objectsListBox.Width = objPanel.Width - objPanel.Padding.Right - _objectsListBox.Left;
			_objectsListBox.QueryRowBkColor += (InputRoll _, int index, ref Color output) =>
			{
				output = Color.White;
				if (_objectsListBox.CurrentCell?.RowIndex == index && !_objectsListBox.IsRowSelected(index)) output = Color.LightGray;
			};
			_objectsListBox.AllColumns.Add(new(COL_TYPE, 100, COL_TYPE));
			_objectsListBox.AllColumns.Add(new(COL_ID, 50, COL_ID));
			_objectsListBox.AllColumns.Add(new(COL_SPAWN, 74, COL_SPAWN));
			_objectsListBox.AllColumns.Add(new(COL_ADDR, 72, COL_ADDR));
			_objectsListBox.QueryItemText += _objectsListBox_QueryItemText;
			_objectsListBox.DoubleClick += ObjectsListBox_DoubleClick;
			_objectsListBox.SelectedIndexChanged += _objectsListBox_SelectedIndexChanged;
			_objectsListBox.PointedCellChanged += _objectsListBox_PointedCellChanged;
			objPanel.Controls.Add(_objectsListBox);

			_copyAddressItem = new("Copy address", null, (_, _) => Clipboard.SetText(SelectedItem!.obj.address.ToString("X8")));
			_objectsContextMenu.Items.Add(_copyAddressItem);
			_objectsContextMenu.Opened += (_, _) =>
			{
				_copyAddressItem.Visible = SelectedItem != null;
			};
		}

		private void InitializeDrawingPanel(Panel parent)
		{
			_drawingPanel = new()
			{
				Location = new(0, 0),
				Size = new(180, 60),
				BorderStyle = BorderStyle.None,
			};

			Label basicWatchesLabel = new()
			{
				Text = "Draw baisc watches",
				Location = new(3, 5),
				AutoSize = true,
			};
			_drawingPanel.Controls.Add(basicWatchesLabel); // AutoSize does not work until it's added.

			_drawBasicWatchesBox = new()
			{
				Location = new(basicWatchesLabel.Right + basicWatchesLabel.Margin.Right, 3),
				Minimum = -1,
				Value = 0,
				Maximum = 1,
				Width = 40,
			};
			_drawBasicWatchesBox.ValueChanged += _drawBasicWatchesBox_ValueChanged;
			_drawingPanel.Controls.Add(_drawBasicWatchesBox);

			_drawMarioBox = new()
			{
				Text = "Draw Mario",
				Location = new(5, _drawBasicWatchesBox.Bottom + _drawBasicWatchesBox.Margin.Bottom),
				AutoSize = true,
			};
			_drawMarioBox.CheckedChanged += (_, _) => Redraw();
			_drawingPanel.Controls.Add(_drawMarioBox);
			_drawObjectsBox = new()
			{
				Text = "Draw objects",
				Location = new(5, _drawMarioBox.Bottom + _drawMarioBox.Margin.Bottom),
				AutoSize = true,
			};
			_drawObjectsBox.CheckedChanged += (_, _) => Redraw();
			_drawingPanel.Controls.Add(_drawObjectsBox);

			parent.Controls.Add(_drawingPanel);
		}

		private void InitializeGhostPanel(Panel parent)
		{
			_ghostPanel = new()
			{
				Location = new(0, _drawingPanel.Bottom + 20),
				Size = new(200, 50),
				BorderStyle = BorderStyle.None,
			};

			Label offsetLabel = new()
			{
				Text = "Ghost offset:",
				AutoSize = true,
				Location = new(3, 5),
			};
			_ghostPanel.Controls.Add(offsetLabel);

			_ghostOffsetBox = new()
			{
				Location = new(offsetLabel.Right + offsetLabel.Margin.Right, 3),
				Maximum = 99999,
				Minimum = -99999,
				Width = 40,
			};
			_ghostPanel.Controls.Add(_ghostOffsetBox);
			_ghostOffsetBox.ValueChanged += (_, _) => Redraw();

			_recordGhostButton = new()
			{
				Location = new(3, _ghostOffsetBox.Bottom + _ghostOffsetBox.Margin.Bottom),
				Text = "Record ghost",
				Width = 100,
			};
			_recordGhostButton.Click += _recordGhostButton_Click;
			_ghostPanel.Controls.Add(_recordGhostButton);

			parent.Controls.Add(_ghostPanel);
		}

		private void _recordGhostButton_Click(object sender, System.EventArgs e)
		{
			_recording = !_recording;
			if (_recording)
			{
				_recordGhostButton.Text = "RECORDING";
				_recordGhostButton.ForeColor = Color.Red;
			}
			else
			{
				_recordGhostButton.Text = "Record ghost";
				_recordGhostButton.ForeColor = SystemColors.ControlText;
			}
		}

		private void _drawBasicWatchesBox_ValueChanged(object sender, System.EventArgs e)
		{
			Redraw();
		}

		private bool _suspendSelection = false;
		private void _objectsListBox_SelectedIndexChanged(object sender, System.EventArgs e)
		{
			if (_suspendSelection) return;
			_selectedObjectIds = _objectsListBox.SelectedRows.Select(i => _displayedObjects[i].id).ToList();
			Redraw();
		}

		private void _objectsListBox_QueryItemText(InputRoll sender, int index, RollColumn column, out string text, ref int offsetX, ref int offsetY)
		{
			if (index >= _displayedObjects.Count)
			{
				text = "";
				return;
			}

			ObjectForListBox boxObj = _displayedObjects[index];
			text = column.Name switch
			{
				COL_ADDR => boxObj.obj.address.ToString("X8"),
				COL_ID => boxObj.id,
				COL_SPAWN => boxObj.spawnFrame == -1 ? "???" : boxObj.spawnFrame.ToString(),
				COL_TYPE => boxObj.type,
				_ => ""
			};
		}

		private void _objectsListBox_PointedCellChanged(InputRoll sender, InputRoll.CellChangeEventArgs e)
		{
			_objectsListBox.InvalidateRow(e.NewCell?.RowIndex ?? -1);
			_objectsListBox.InvalidateRow(e.OldCell?.RowIndex ?? -1);

			Redraw();
		}

		private const string LEVEL_REC_EXT = "ndgl";

		private void _saveRunAsItem_Click(object sender, System.EventArgs e)
		{
			SaveFileDialog sfd = new() {
				DefaultExt = LEVEL_REC_EXT,
				FileName = string.Empty,
				Filter = $"Deets ghost (*.{LEVEL_REC_EXT})|*.{LEVEL_REC_EXT}",
				InitialDirectory = Settings.lastGhostPath,
				RestoreDirectory = true, // dumb
				ValidateNames = false, // only raises confusing errors, doesn't affect result
			};
			if (sfd.ShowDialog() != DialogResult.OK) return;

			_recordedData.Save(sfd.FileName);
			Settings.lastGhostPath = new FileInfo(sfd.FileName).Directory.FullName;
		}

		private void _saveGhostAsItem_Click(object sender, System.EventArgs e)
		{
			if (_startLevelFrame == -1)
			{
				MessageBox.Show("I don't know when the level started! Please re-play the level intro.");
				return;
			}

			MessageBox.Show($"The current start of level frame is {_startLevelFrame}. If that isn't right, cancel and re-play the level intro.");
			SaveFileDialog sfd = new() {
				DefaultExt = LEVEL_REC_EXT,
				FileName = string.Empty,
				Filter = $"Deets ghost (*.{LEVEL_REC_EXT})|*.{LEVEL_REC_EXT}",
				InitialDirectory = Settings.lastGhostPath,
				RestoreDirectory = true, // dumb
				ValidateNames = false, // only raises confusing errors, doesn't affect result
			};
			if (sfd.ShowDialog() != DialogResult.OK) return;

			_recordedData.SaveSingle(sfd.FileName, G.CurrentLevelForRecording);
			Settings.lastGhostPath = new FileInfo(sfd.FileName).Directory.FullName;
		}

		private void _loadGhostItem_Click(object sender, System.EventArgs e)
		{
			OpenFileDialog ofd = new() {
				FileName = string.Empty,
				Filter = $"Deets ghost (*.{LEVEL_REC_EXT}|*.{LEVEL_REC_EXT}",
				InitialDirectory = Settings.lastGhostPath,
				RestoreDirectory = true, // dumb
				ValidateNames = false, // only raises confusing errors, doesn't affect result
			};
			if (ofd.ShowDialog() != DialogResult.OK) return;

			_recordedData = Recording.Load(ofd.FileName);
			Settings.lastGhostPath = new FileInfo(ofd.FileName).Directory.FullName;
		}

		private void _rngButton_Click(object sender, System.EventArgs e)
		{
			if (_rngForm != null)
			{
				if (!_rngForm.Visible)
				{
					_rngForm = null;
				}
				else
				{
					_rngForm.BringToFront();
					return;
				}
			}
			_rngForm = new RngForm(Memory, DebugCore, this);
			_rngForm.FormClosed += (_, _) => _rngForm = null;
			_rngForm.Show();
		}
	}
}
