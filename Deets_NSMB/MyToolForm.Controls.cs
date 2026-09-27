using System.Drawing;
using System.Windows.Forms;

namespace Deets_NSMB
{
	internal partial class MyToolForm
	{
		private ListBox _objectsListBox = null!;

		private CheckBox _drawMarioBox = null!;
		private CheckBox _drawObjectsBox = null!;
		private NumericUpDown _drawBasicWatchesBox = null!;

		private Panel _ghostPanel = null!;
		private NumericUpDown _ghostOffsetBox = null!;
		private Button _recordGhostButton = null!;

		private Button _rngButton = null!;
		private RngForm? _rngForm;

		private void InitializeComponents()
		{
			this.Size = new(390, 260);

			InitializeObjectsPanel();
			InitializeDrawingPanel();
			InitializeGhostPanel();

			_rngButton = new()
			{
				Location = new(5, _ghostPanel.Bottom + 3),
				Text = "RNG",
				Width = 50,
			};
			_rngButton.Click += (_, _) =>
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
				_rngForm = new RngForm(Memory, DebugCore);
				_rngForm.Show();
			};
			Controls.Add(_rngButton);
		}

		private void InitializeObjectsPanel()
		{
			Panel objPanel = new()
			{
				Location = new(170, 0),
				Size = new(180, 200),
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
				BorderStyle = BorderStyle.None,
			};

			Label objLabel = new()
			{
				Text = "Objects",
				Location = new(3, 3),
				AutoSize = true,
			};
			objPanel.Controls.Add(objLabel);

			_objectsListBox = new()
			{
				Location = new(3, objLabel.Bottom + 3),
				Size = new(200, 170),
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
			};
			_objectsListBox.DoubleClick += ObjectsListBox_DoubleClick;
			objPanel.Controls.Add(_objectsListBox);

			Controls.Add(objPanel);
		}

		private void InitializeDrawingPanel()
		{
			Panel drawingPanel = new()
			{
				Location = new(0, 0),
				Size = new(180, 100),
				BorderStyle = BorderStyle.None,
			};

			Label basicWatchesLabel = new()
			{
				Text = "Draw baisc watches",
				Location = new(3, 5),
				AutoSize = true,
			};
			drawingPanel.Controls.Add(basicWatchesLabel); // AutoSize does not work until it's added.

			_drawBasicWatchesBox = new()
			{
				Location = new(basicWatchesLabel.Right + basicWatchesLabel.Margin.Right, 3),
				Minimum = -1,
				Value = 0,
				Maximum = 1,
				Width = 40,
			};
			_drawBasicWatchesBox.ValueChanged += _drawBasicWatchesBox_ValueChanged;
			drawingPanel.Controls.Add(_drawBasicWatchesBox);

			_drawMarioBox = new()
			{
				Text = "Draw Mario",
				Location = new(5, _drawBasicWatchesBox.Bottom + _drawBasicWatchesBox.Margin.Bottom),
				AutoSize = true,
			};
			drawingPanel.Controls.Add(_drawMarioBox);
			_drawObjectsBox = new()
			{
				Text = "Draw objects",
				Location = new(5, _drawMarioBox.Bottom + _drawMarioBox.Margin.Bottom),
				AutoSize = true,
			};
			drawingPanel.Controls.Add(_drawObjectsBox);

			Controls.Add(drawingPanel);
		}

		private void InitializeGhostPanel()
		{
			_ghostPanel = new()
			{
				Location = new(0, 120),
				Size = new(200, 60),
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

			_recordGhostButton = new()
			{
				Location = new(3, _ghostOffsetBox.Bottom + _ghostOffsetBox.Margin.Bottom),
				Text = "Record ghost",
				Width = 100,
			};
			_recordGhostButton.Click += _recordGhostButton_Click;
			_ghostPanel.Controls.Add(_recordGhostButton);

			Controls.Add(_ghostPanel);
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
			Gui.ClearText();
			DrawBasicWatches();
		}
	}
}
