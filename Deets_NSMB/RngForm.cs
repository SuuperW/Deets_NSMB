using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

using BizHawk.Client.Common;
using BizHawk.Client.EmuHawk;
using BizHawk.Common.CollectionExtensions;
using BizHawk.Emulation.Common;

namespace Deets_NSMB
{
	internal class RngForm : Form
	{
		internal enum RngSource
		{
			Invalid,
			
			Jump,
			Throw,
			BrokenBlock,
			Background,
			Inventory,
			Overworld,
			OverworldSpawn,
			RedBlockItem,
			HammerBroItem,
			Tile,
			Bubbles,
			CoinBubble,
			ObstacleBubble,
			ScreenShake,
			IntroBird,
			IntroToad,

			EruptionSpread,
			EruptionSpawnTimer,
			EruptionRockSize,
			FallingRockCount,
			FallingRockSpread,
			FallingRockSizes,
			FallingRockTimer,
			FallingRockSpeed,
			FallingRockRotation,
			RockDebris,

			EnemyStart,
			HammerBro,
			FireBro,
			FireBroSmallJump,
			FireBroBigJump,
			FireBroTimer,
			BoomerangBro,
			SledgeBroTimer,
			Skeeter,
			Broozer,
			FireballAnimation,
			Fireball,
			BowserJr,
			DryBowserDeath,
			DryBowserShake,
			PokeyBoss,
		};

		internal class RngEvent
		{
			public required RngSource source;
			public required string result;
			public required int frame;
			public byte[]? stack;
		}

		private const uint RNG_ADDR = 0x02088A68;

		private MyToolForm _parent;
		private IMemoryApi _memory;
		private IDebuggable _core;

		private bool _stateLoaded = false;

		private List<RngEvent> _events = new();
		private List<RngEvent> _shownEvents = new();
		private List<RngEvent> _thisFrameEvents = new();

		private Panel _statusPanel;
		private Label _stateLabel;
		private Label _changesLabel;
		private NumericUpDown _changesSinceNum;
		private SortedList<int, int> _changesPerFrame = new();
		private SortedList<int, uint> _rngStatePerFrame = new();
		private int _callsThisFrame = 0;

		private MenuStrip _mainMenu;

		private int _totalChangeCount = 0;
		private bool _hasValidChangeCount = true;
		private Label _sinceLabel;

		private int ChangesStartFrame => (int)_changesSinceNum.Value;
		private bool TrackingByState => _changesStartState != 0;
		private uint _changesStartState = 0;

		private Dictionary<RngSource, CheckBox> _showBoxes;
		private Panel _showPanel;
		private List<CheckBox> _enemyBoxes;
		private bool _suspendCheckEvents = false;

		private Panel _eventsPanel;
		private InputRoll _eventsListBox;
		private ContextMenuStrip _eventsContextMenu;
		private ToolStripMenuItem _autoScrollItem;

		private const string COL_SOURCE = "source";
		private const string COL_RESULT = "result";
		private const string COL_FRAME = "frame";

		private IMemoryCallback? _callback;

		public SimLog simLog = new();

		public RngForm(IMemoryApi memory, IDebuggable core, MyToolForm parent)
		{
			_memory = memory;
			_core = core;
			_parent = parent;

			Text = "RNG Deets";
			ClientSize = new(400, 220);

			_mainMenu = null!;
			MakeMainMenu();

			Panel mainPanel = new()
			{
				// Dock = DockStyle.Fill, // this puts it under the menu strip!
				Location = new(0, _mainMenu.Bottom),
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
				Padding = new(3),
			};
			mainPanel.Width = this.ClientSize.Width;
			mainPanel.Height = this.ClientSize.Height - mainPanel.Top;
			this.Controls.Add(mainPanel);

			// set in MakeStatusPanel
			_statusPanel = null!;
			_stateLabel = null!;
			_changesLabel = null!;
			_changesSinceNum = null!;
			_sinceLabel = null!;
			MakeStatusPanel(mainPanel);

			// set in MakeCheckboxesPanel
			_enemyBoxes = null!;
			_showPanel = null!;
			_showBoxes = null!;
			MakeCheckboxesPanel(mainPanel);

			// set in MakeEventsPanel
			_eventsPanel = null!;
			_eventsListBox = null!;
			_eventsContextMenu = null!;
			_autoScrollItem = null!;
			MakeEventsPanel(mainPanel);


			Engage();

			this.FormClosed += (_, _) => Disengage();

			_showBoxes[RngSource.Jump].Checked = true;
		}

		private void MakeStatusPanel(Control parent)
		{
			_statusPanel = new()
			{
				Location = new(0, 0),
				Size = new(99, 25),
				Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
				Padding = new(3),
			};
			_statusPanel.Width = parent.Width;
			parent.Controls.Add(_statusPanel);

			_stateLabel = new()
			{
				Location = new(5, 5),
				Text = $"State: 0x{_memory.ReadU32(RNG_ADDR, ARM9.Bus):X8}",
				AutoSize = true,
			};
			_statusPanel.Controls.Add(_stateLabel);

			_changesLabel = new()
			{
				Location = new(_stateLabel.Right + 8, 5),
				Text = "Changes: 000000",
				AutoSize = true,
			};
			_statusPanel.Controls.Add(_changesLabel);

			_sinceLabel = new()
			{
				Location = new(_changesLabel.Right + 6, 5),
				Text = "since frame ",
				AutoSize = true,
			};
			_statusPanel.Controls.Add(_sinceLabel);

			_changesSinceNum = new()
			{
				Location = new(_sinceLabel.Right + 2, 3),
				Minimum = 0,
				Maximum = 9999999,
				Width = 80,
			};
			_changesSinceNum.Value = _parent.Emulator.Frame;
			_changesSinceNum.ValueChanged += (_, _) => {
				CountRngCalls();
				UpdateTotalChangesLabel();
			};
			_statusPanel.Controls.Add(_changesSinceNum);

			_changesLabel.Text = "Changes: 0";
		}

		private void MakeCheckboxesPanel(Control parent)
		{
			_showPanel = new()
			{
				Location = new(0, _statusPanel.Bottom),
				Size = new(128, 99),
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left,
				Padding = new(3),
				AutoScroll = true,
			};
			_showPanel.Height = parent.Height - parent.Padding.Bottom - _showPanel.Top;
			parent.Controls.Add(_showPanel);
			Label showLabel = new()
			{
				Location = new(5, 5),
				Text = "Show:",
				AutoSize = true,
			};
			_showPanel.Controls.Add(showLabel);
			
			int boxX = 5;
			int boxY = showLabel.Bottom + 3;
			_showBoxes = new();
			CheckBox invalidBox = new() { Checked = true };
			_showBoxes.Add(RngSource.Invalid, invalidBox);

			CheckBox MakeCheckbox(RngSource source)
			{
				CheckBox box = new()
				{
					Text = source.ToString(),
					Location = new(boxX, boxY),
					AutoSize = true,
				};
				_showBoxes.Add(source, box);
				_showPanel.Controls.Add(box);

				boxY += box.Height + 3; // access Height AFTER adding the control
				return box;
			}

			CheckBox allBox = new() { Text = "All", Location = new(boxX, boxY), AutoSize = true };
			_showPanel.Controls.Add(allBox);
			boxY += allBox.Height + 3;
			allBox.CheckStateChanged += (_, _) =>
			{
				if (allBox.CheckState == CheckState.Indeterminate) return;
				_suspendCheckEvents = true;
				foreach (CheckBox box in _showBoxes.Values)
					box.Checked = allBox.Checked;
				_showBoxes[RngSource.Invalid].Checked = true;
				_suspendCheckEvents = false;
				UpdateShownEvents();
			};

			MakeCheckbox(RngSource.Jump);
			MakeCheckbox(RngSource.Throw);
			MakeCheckbox(RngSource.Overworld);
			MakeCheckbox(RngSource.OverworldSpawn);
			MakeCheckbox(RngSource.RedBlockItem);
			MakeCheckbox(RngSource.HammerBroItem);
			MakeCheckbox(RngSource.Background);
			MakeCheckbox(RngSource.Inventory);
			MakeCheckbox(RngSource.BrokenBlock);
			MakeCheckbox(RngSource.Bubbles);
			MakeCheckbox(RngSource.CoinBubble);
			MakeCheckbox(RngSource.ObstacleBubble);
			MakeCheckbox(RngSource.Tile);
			MakeCheckbox(RngSource.ScreenShake);
			MakeCheckbox(RngSource.IntroBird);
			MakeCheckbox(RngSource.IntroToad);

			MakeCheckbox(RngSource.EruptionSpread);
			MakeCheckbox(RngSource.EruptionSpawnTimer);
			MakeCheckbox(RngSource.EruptionRockSize);
			MakeCheckbox(RngSource.FallingRockCount);
			MakeCheckbox(RngSource.FallingRockSpread);
			MakeCheckbox(RngSource.FallingRockSizes);
			MakeCheckbox(RngSource.FallingRockTimer);
			MakeCheckbox(RngSource.FallingRockSpeed);
			MakeCheckbox(RngSource.FallingRockRotation);
			MakeCheckbox(RngSource.RockDebris);

			CheckBox allEnemyBox = MakeCheckbox(RngSource.EnemyStart);
			allEnemyBox.Text = "All enemies";
			_enemyBoxes = new();
			boxX += 14;
			_enemyBoxes.Add(MakeCheckbox(RngSource.HammerBro));
			_enemyBoxes.Add(MakeCheckbox(RngSource.FireBro));
			_enemyBoxes.Add(MakeCheckbox(RngSource.FireBroSmallJump));
			_enemyBoxes.Add(MakeCheckbox(RngSource.FireBroBigJump));
			_enemyBoxes.Add(MakeCheckbox(RngSource.FireBroTimer));
			_enemyBoxes.Add(MakeCheckbox(RngSource.BoomerangBro));
			_enemyBoxes.Add(MakeCheckbox(RngSource.SledgeBroTimer));
			_enemyBoxes.Add(MakeCheckbox(RngSource.Skeeter));
			_enemyBoxes.Add(MakeCheckbox(RngSource.Broozer));
			_enemyBoxes.Add(MakeCheckbox(RngSource.FireballAnimation));
			_enemyBoxes.Add(MakeCheckbox(RngSource.Fireball));
			_enemyBoxes.Add(MakeCheckbox(RngSource.BowserJr));
			_enemyBoxes.Add(MakeCheckbox(RngSource.DryBowserDeath));
			_enemyBoxes.Add(MakeCheckbox(RngSource.DryBowserShake));
			_enemyBoxes.Add(MakeCheckbox(RngSource.PokeyBoss));

			foreach (CheckBox box in _showBoxes.Values)
			{
				box.CheckedChanged += (s, e) =>
				{
					if (_suspendCheckEvents) return;
					allBox.CheckState = CheckState.Indeterminate;
					UpdateShownEvents();
				};
			}

			allEnemyBox.CheckedChanged += (_, _) =>
			{
				foreach (CheckBox box in _enemyBoxes)
					box.Checked = allEnemyBox.Checked;
			};
		}

		private void MakeEventsPanel(Control parent)
		{
			_eventsPanel = new()
			{
				Location = new(_showPanel.Right + 2, _statusPanel.Bottom),
				Size = new(99, 99),
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
				Padding = new(3),
			};
			_eventsPanel.Width = parent.Width - parent.Padding.Right - _eventsPanel.Left;
			_eventsPanel.Height = parent.Height - parent.Padding.Bottom - _eventsPanel.Top;
			parent.Controls.Add(_eventsPanel);

			Label eventsLabel = new()
			{
				Location = new(5, 5),
				Text = "Events",
				AutoSize = true,
			};
			_eventsPanel.Controls.Add(eventsLabel);

			_eventsContextMenu = new();
			_eventsListBox = new()
			{
				Location = new(3, eventsLabel.Bottom + 3),
				Size = new(99, 99),
				Font = eventsLabel.Font,
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
				BackColor = Color.White,
				GridLines = false,
				FullRowSelect = true,
				AllowColumnResize = true,
				ContextMenuStrip = _eventsContextMenu,
			};
			_eventsListBox.Height = _eventsPanel.Height - _eventsPanel.Padding.Bottom - _eventsListBox.Top;
			_eventsListBox.Width = _eventsPanel.Width - _eventsPanel.Padding.Right - _eventsListBox.Left;
			_eventsListBox.QueryRowBkColor += (InputRoll _, int _, ref Color output) => output = Color.White;
			_eventsListBox.AllColumns.Add(new(COL_SOURCE, 88, COL_SOURCE));
			_eventsListBox.AllColumns.Add(new(COL_FRAME, 60, COL_FRAME));
			_eventsListBox.AllColumns.Add(new(COL_RESULT, 96, COL_RESULT));
			_eventsListBox.QueryItemText += _eventsListBox_QueryItemText;
			_eventsListBox.SelectedIndexChanged += _eventsListBox_SelectedIndexChanged;
			_eventsPanel.Controls.Add(_eventsListBox);

			_eventsContextMenu.Items.Add("Clear", null, (_, _) =>
			{
				_events.Clear();
				_shownEvents.Clear();
				_eventsListBox.RowCount = 0;
			});
			_eventsContextMenu.Items.Add("Hide this source", null, (_, _) =>
			{
				if (!_eventsListBox.AnyRowsSelected) return;
			
				RngEvent rngEvent = _shownEvents[_eventsListBox.FirstSelectedRowIndex];
				if (!_showBoxes.TryGetValue(rngEvent.source, out CheckBox box))
				{
					MessageBox.Show($"Checkbox for source {rngEvent.source} not found.");
					return;
				}

				box.Checked = false;
			});
			_autoScrollItem = new("Auto scroll");
			_autoScrollItem.CheckOnClick = true;
			_autoScrollItem.Checked = true;
			_eventsContextMenu.Items.Add(_autoScrollItem);
		}

		private void MakeMainMenu()
		{
			_mainMenu = new();
			this.Controls.Add(_mainMenu);

			// monitor
			ToolStripMenuItem monitorMenu = new("&Monitor");
			_mainMenu.Items.Add(monitorMenu);

			ToolStripMenuItem monitoringItem = new("&Monitoring");
			monitoringItem.CheckOnClick = true;
			monitoringItem.Checked = simLog.active;
			monitorMenu.DropDownItems.Add(monitoringItem);
			monitoringItem.Click += (_, _) => simLog.active = monitoringItem.Checked;
			monitorMenu.DropDownOpened += (_, _) => monitoringItem.Checked = simLog.active;

			ToolStripMenuItem copyLogItem = new("&Copy log");
			monitorMenu.DropDownItems.Add(copyLogItem);
			copyLogItem.Click += (_, _) =>
			{
				Clipboard.SetText(simLog.GetLogString());
			};

			ToolStripMenuItem clearLogItem = new("Clear log");
			monitorMenu.DropDownItems.Add(clearLogItem);
			clearLogItem.Click += (_, _) =>
			{
				bool active = simLog.active;
				simLog = new();
				simLog.active = active;
			};

			// settings
			ToolStripMenuItem settingsMenu = new("&Settings");
			_mainMenu.Items.Add(settingsMenu);

			ToolStripMenuItem trackFrameItem = new("Track from current frame");
			settingsMenu.DropDownItems.Add(trackFrameItem);
			trackFrameItem.Click += (_, _) =>
			{
				_changesSinceNum.Value = _parent.Emulator.Frame;
				_changesSinceNum.Visible = true;
				_changesStartState = 0;
				_sinceLabel.Text = "since frame ";
				CountRngCalls();
				UpdateTotalChangesLabel();
			};

			ToolStripMenuItem trackStateItem = new("Track from current state");
			settingsMenu.DropDownItems.Add(trackStateItem);
			trackStateItem.Click += (_, _) =>
			{
				_changesSinceNum.Visible = false;
				_changesStartState = _memory.ReadU32(RNG_ADDR, ARM9.Bus);
				_sinceLabel.Text = $"since frame {_changesStartState:X}";
				CountRngCalls();
				UpdateTotalChangesLabel();
			};
		}

		private void _eventsListBox_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (!_eventsListBox.AnyRowsSelected) return;
			
			RngEvent rngEvent = _shownEvents[_eventsListBox.FirstSelectedRowIndex];
			if (rngEvent.stack == null) return;

			StringBuilder sb = new();
			for (int i = 0; i < rngEvent.stack.Length; i += 4)
			{
				sb.Append(BitConverter.ToUInt32(rngEvent.stack, i).ToString("X"));
				sb.Append(" ");
			}
			Clipboard.SetText(sb.ToString());
		}

		private void Engage()
		{
			_callback = new MemoryCallback(
				scope: "ARM9 System Bus",
				type: MemoryCallbackType.Write,
				name: "RngDeet",
				TheRngHook,
				RNG_ADDR,
				null
			);
			_core.MemoryCallbacks.Add(_callback);

			if (_parent.TAStudio != null)
			{
				_parent.TAStudio.AddColumn("rng", "rng", 30, 0);
				_parent.TAStudio.AddQueryItemTextCallback(QueryCellText);
				_parent.TAStudio.GreenzoneInvalidatedCallback += OnInvalidated;
				_parent.TAStudio.BranchLoadedCallback += OnBranchLoad;
				_parent.ClientApi.StateLoaded += StateLoadHandler;
			}
			_rngStatePerFrame[_parent.Emulator.Frame] = _memory.ReadU32(RNG_ADDR, ARM9.Bus);
		}

		private void Disengage()
		{
			if (_callback == null) return;

			_core.MemoryCallbacks.Remove(_callback);
			_callback = null;

			if (_parent.TAStudio != null)
			{
				_parent.TAStudio.RemoveQueryItemTextCallback(QueryCellText);
				_parent.TAStudio.GreenzoneInvalidatedCallback -= OnInvalidated;
				_parent.TAStudio.BranchLoadedCallback -= OnBranchLoad;
				_parent.ClientApi.StateLoaded -= StateLoadHandler;
			}
		}

		private RngEvent? _lastEvent;
		private int _consecutiveTiles = 0;
		private uint? TheRngHook(uint addr, uint value, uint flags)
		{
			_callsThisFrame++;

			var registers = _core.GetCpuFlagsAndRegisters();
			uint lr = (uint)registers["ARM9 r14"].Value;
			uint sp = (uint)registers["ARM9 r13"].Value;
			uint r4 = (uint)registers["ARM9 r4"].Value;
			uint raw = (uint)registers["ARM9 r1"].Value; // the hook is on RNG write, which is str r1, [r0]

			RngSource source = RngSource.Invalid;
			bool show = true;

			uint nextReturn = _memory.ReadU32(sp + 4, ARM9.Bus);
			string result = $"? {nextReturn:X8}";
			if (nextReturn == 0x2113350 /* wall */ || nextReturn == 0x2114544 /* double */)
			{
				source = RngSource.Jump;
				result = "";
			}
			else if (nextReturn == 0x2131F24)
			{
				source = RngSource.PokeyBoss;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 6)} / 5";
			}
			else if (nextReturn == 0x20DAFC0)
			{
				source = RngSource.Overworld;
				uint max = (uint)registers["ARM9 r4"].Value;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, max)} / {max - 1}";
			}
			else if (nextReturn == 0x20DA79C)
			{
				source = RngSource.OverworldSpawn;
				uint max = (uint)registers["ARM9 r5"].Value;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, max)} / {max - 1}";
			}
			else if (nextReturn is 0x20C0BEC /* init */ or 0x20BF688 /* get, reset */)
			{
				source = RngSource.Inventory;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 90)} / {89}";
			}
			else if (nextReturn is 0x20B58B4 /* underground */ or 0x20B593C /* grassy or ghosty */ or 0x20B5728 /* snowy */ or 0x20B5868 /* water */)
			{
				source = RngSource.Tile;
				uint tileId = (raw >> 8) & 0x7;
				result = $"{tileId} / 8";
				_consecutiveTiles++;
				if (_consecutiveTiles > 1 && _lastEvent?.source == RngSource.Tile)
				{
					_lastEvent.result = $"{_consecutiveTiles} tiles/calls";
					show = false;
				}
			}
			else if (nextReturn is 0x20B58B4 /* volcanic */)
			{
				source = RngSource.Tile;
				uint tileId = (raw >> 8) & 0x3;
				result = $"{tileId} / 4";
				_consecutiveTiles++;
				if (_consecutiveTiles > 1 && _lastEvent?.source == RngSource.Tile)
				{
					_lastEvent.result = $"{_consecutiveTiles} tiles/calls";
					show = false;
				}
			}
			else if (nextReturn == 0x20B6600)
			{
				source = RngSource.Background;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 128)} / {127}";
			}
			else if (nextReturn == 0x215C4A8)
			{
				source = RngSource.RedBlockItem;
				bool allowMini = _memory.ReadByte(0x02088c18, ARM9.Bus) != 0;
				bool allowMega = (uint)registers["ARM9 r4"].Value == 1;
				NumberGenerator.RedBlockItemResult itemResult = NumberGenerator.RedBlockItem(raw, allowMega, allowMini);
				result = $"{itemResult.item}";
			}
			else if (nextReturn is 0x215c504 or 0x215c54c)
			{
				if (_lastEvent?.source == RngSource.RedBlockItem)
				{
					_lastEvent.result += " (2 calls)";
					show = false;
				}
			}
			else if (nextReturn == 0x215DE24)
			{
				source = RngSource.HammerBroItem;
				uint bro = (uint)registers["ARM9 r5"].Value;
				bool allowMega = _memory.ReadU16(bro + 0x5b4, ARM9.Bus) != 0;
				result = NumberGenerator.HammerBroItem(raw, allowMega).ToString();
			}
			else if (nextReturn == 0x20D54B4)
			{
				source = RngSource.BrokenBlock;
				result = "1 calls";
			}
			else if (nextReturn == 0x20E48CC)
			{
				if (_lastEvent?.source == RngSource.BrokenBlock && _lastEvent.result == "1 calls")
				{
					_lastEvent.result = "2 calls";
					show = false;
				}
				else
				{
					source = RngSource.BrokenBlock;
					result = "1 calls";
				}
			}
			else if (nextReturn is 0x20E49F4 or 0x20E4A10 or 0x20E49D4 or 0x20E49BC)
			{
				if (_lastEvent?.source == RngSource.BrokenBlock)
				{
					int count = int.Parse(_lastEvent.result.Substring(startIndex: 0, length: _lastEvent.result.IndexOf(' ')));
					_lastEvent.result = $"{count + 1} calls";
					show = false;
				}
			}
			else if (nextReturn == 0x210E918)
			{
				source = RngSource.Throw;
				result = "";
			}
			else if (nextReturn is 0x218A63C /* start search */ or 0x218A794 /* reset search */)
			{
				source = RngSource.Broozer;
				result = $"{raw & 0x3f} / 63";
			}
			else if (nextReturn == 0x215D9B0)
			{
				source = RngSource.HammerBro;
				result = NumberGenerator.GetStandardRandomResult(raw, 3) == 0 ? "A" : "B";
			}
			else if (nextReturn == 0x215D8E8)
			{
				source = RngSource.HammerBro;
				result = $"{((raw >> 16) & 0x3e) >> 1} / 31";
			}
			else if (nextReturn == 0x2142A40)
			{
				source = RngSource.Skeeter;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 17)} / 16";
			}
			else if (nextReturn is 0x217E7A4 or 0x217E7CC)
			{
				source = RngSource.Bubbles;
				int result1 = NumberGenerator.GetStandardRandomResult(raw, 24);
				int result2 = NumberGenerator.StandardRng(raw, 49);
				result = $"{result1} / 23, {result2} / 48";
			}
			else if (nextReturn == 0x217E3CC)
			{
				if (_lastEvent?.source == RngSource.Bubbles) // should always be true
					show = false;
			}
			else if (nextReturn == 0x213EB28)
			{
				source = RngSource.BowserJr;
				uint a = (raw >> 0x10) & 0x7f;
				result = $"{a} / {0x7f}";
			}
			else if (nextReturn == 0x20D8B7C)
			{
				source = RngSource.CoinBubble;
				result = $"{((raw & 0x7fff) >> 0xe) << 1}";
			}
			else if (nextReturn == 0x2189FD4)
			{
				source = RngSource.ObstacleBubble;
				uint val = (raw & 0x7fff) >> 13;
				result = ((char)(((byte)'A') + val)).ToString();
			}
			else if (nextReturn is 0x20F992C /* in level */ or 0x20D1A50 /* world map */ or 0x20AD5D0 /* volcano */)
			{
				source = RngSource.ScreenShake;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 8)} / 7";
			}
			else if (nextReturn == 0x2148480) // tail X offset
			{
				source = RngSource.FireballAnimation;
				result = $"{(raw >> 0x10) & 7} (7)";
			}
			else if (nextReturn == 0x21480BC) // timer
			{
				source = RngSource.Fireball;
				result = $"{(raw >> 0x10) & 0x3f} / {0x3f}";
			}
			else if (nextReturn is 0x20D9188 /* first 654 calls */ or 0x20D9120 /* next 326 */)
			{
				source = RngSource.IntroBird;
				result = $"{(raw >> 0x10) & 0x7ff:x} / 0x7ff";
			}
			else if (nextReturn == 0x20D83C8 /* timer */)
			{
				source = RngSource.IntroToad;
				result = $"{(raw >> 0x10) & 0xff:x} / 0xff";
			}
			else if (nextReturn == 0x20D7E6C /* animation choice */)
			{
				source = RngSource.IntroToad;
				bool anim = ((raw >> 0x10) & 1) != 0;
				result = anim ? "A" : "B";
			}
			else if (nextReturn == 0x020d7e9c /* direction */)
			{
				if (_lastEvent?.source == RngSource.IntroToad) // should always be true
				{
					bool dir = ((raw >> 0x10) & 1) != 0;
					_lastEvent.result = $"{_lastEvent.result} {(dir ? "R" : "L")}";
					show = false;
				}
			}
			else if (nextReturn == 0x20D82E8 /* final RNG timer */)
			{
				source = RngSource.IntroToad;
				result = $"{(raw >> 0x10) & 0xff:x} / 0xff";
			}
			else if (nextReturn == 0x212FC54)
			{
				source = RngSource.DryBowserDeath;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 0x7fff)} / 0x7ffe";
			}
			else if (nextReturn == 0x21742C0)
			{
				source = RngSource.SledgeBroTimer;
				result = $"{(raw >> 0x10) & 0x3f} / 0x3f";
			}
			else if (nextReturn == 0x21732BC)
			{
				source = RngSource.FireBroSmallJump;
				bool v = ((raw >> 0x10) & 1) != 0;
				result = v ? "Yes" : "No";
				// then it checks another thing!
				if (r4 == 0) result += " (ignored)";
			}
			else if (nextReturn == 0x217311C)
			{
				source = RngSource.FireBro; // unknown what specifically this is for
				result = $"{raw >> 0x10} / 0x8000";
			}
			else if (nextReturn == 0x21731EC)
			{
				source = RngSource.FireBroTimer;
				bool v = ((raw >> 0x10) & 0x80) == 0;
				result = v ? "A (48)" : "B (80)";
			}
			else if (nextReturn == 0x2173224)
			{
				source = RngSource.FireBroBigJump;
				bool v = ((raw >> 0x10) & 0x80) == 0;
				result = v ? "Yes" : "No";
				// then it checks another thing!
				if (r4 == 0) result += " (ignored)";
			}
			else if (nextReturn == 0x2172E50)
			{
				source = RngSource.BoomerangBro;
				result = $"{(raw >> 0x10) & 3} / 3";
			}
			else if (nextReturn == 0x2164030)
			{
				source = RngSource.EruptionSpread;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 3)} / 2";
			}
			else if (nextReturn == 0x21640CC)
			{
				source = RngSource.EruptionSpawnTimer;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 4)} / 3 (+2)";
			}
			else if (nextReturn == 0x2164254)
			{
				source = RngSource.EruptionRockSize;
				int val = NumberGenerator.GetStandardRandomResult(raw, 3);
				result = (val == 0) ? "big" : "small";
			}
			else if (nextReturn == 0x2163728)
			{
				source = RngSource.FallingRockCount;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 4)} / 3 (+7)";
			}
			else if (nextReturn == 0x2163744)
			{
				source = RngSource.FallingRockSpread;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 6)} / 5";
			}
			else if (nextReturn == 0x2163760)
			{
				source = RngSource.FallingRockSizes;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 10)} / 9";
			}
			else if (nextReturn == 0x21637FC)
			{
				source = RngSource.FallingRockTimer;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 8)} / 7 (+16)";
			}
			else if (nextReturn == 0x2163D68)
			{
				source = RngSource.FallingRockSpeed;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 3)} / 2";
			}
			else if (nextReturn == 0x2163DC4)
			{
				if (_lastEvent?.source == RngSource.FallingRockSpeed) // should always be true
				{
					_lastEvent.result += $" (redo: {NumberGenerator.GetStandardRandomResult(raw, 2)})";
					show = false;
				}
			}
			else if (nextReturn is 0x2163DF4 or 0x02163E18 or 0x02163E3C)
			{
				if (_lastEvent?.source == RngSource.FallingRockRotation)
				{
					_lastEvent.result += $", {NumberGenerator.GetStandardRandomResult(raw, 16)}";
					show = false;
					if (nextReturn == 0x02163E3C) _lastEvent.result += " / 15";
				}
				else
				{
					source = RngSource.FallingRockRotation;
					result = NumberGenerator.GetStandardRandomResult(raw, 16).ToString();
				}
			}
			else if (nextReturn is 0x2148458 or 0x02148484 /* re-calculate */)
			{
				source = RngSource.DryBowserShake;
				result = $"{raw & 3} / 3";
			}
			else if (nextReturn is 0x20e4410 or 0x20e442c or 0x20e4454 or 0x20e4490 or 0x20e4468 or 0x20e44b8 or 0x20e44d8)
			{
				source = RngSource.RockDebris;
				if (_lastEvent?.source == RngSource.RockDebris)
				{
					int count = int.Parse(_lastEvent.result.Substring(startIndex: 0, length: _lastEvent.result.IndexOf(' ')));
					_lastEvent.result = $"{count + 1} calls";
					show = false;
				}
				else
					result = "1 call";
			}

			if (show)
			{
				_lastEvent = new()
				{
					frame = (_core as IEmulator)!.Frame,
					result = result,
					source = source,
					stack = _memory.ReadByteRange(sp, 0x100, ARM9.Bus).ToArray(),
				};
				_thisFrameEvents.Add(_lastEvent);
			}
			if (source != RngSource.Tile) _consecutiveTiles = 0;
			return null;
		}

		// change tracking handlers
		private string? QueryCellText(int frame, string colName)
		{
			if (colName != "rng") return null;
			if (_changesPerFrame.TryGetValue(frame, out int changes))
			{
				string changeStr = changes == 0 ? "-" : changes.ToString();
				if (_parent.TAStudio!.CurrentTasMovie.LagLog[frame].HasValue)
					return changeStr;
				else
					return $"{changeStr}]";
			}
			return "";
		}
		private void OnInvalidated(int frame)
		{
			_rngStatePerFrame.RemoveAll((kvp) => kvp.Key > frame);
		}
		private void OnBranchLoad(int index)
		{
			uint branchRng = _memory.ReadU32(RNG_ADDR, ARM9.Bus);
			_rngStatePerFrame[_parent.Emulator.Frame] = branchRng;
			OnStateLoad();
		}
		private void StateLoadHandler(object sender, StateLoadedEventArgs args)
		{
			OnStateLoad();
		}

		private void UpdateShownEvents()
		{
			_shownEvents = _events.Where(e => _showBoxes[e.source].Checked).ToList();
			_eventsListBox.RowCount = _shownEvents.Count;
		}

		private void _eventsListBox_QueryItemText(InputRoll sender, int index, RollColumn column, out string text, ref int offsetX, ref int offsetY)
		{
			if (index >= _shownEvents.Count)
			{
				text = "";
				return;
			}

			RngEvent rngEvent = _shownEvents[index];
			text = column.Name switch
			{
				COL_FRAME => rngEvent.frame.ToString(),
				COL_RESULT => rngEvent.result,
				COL_SOURCE => rngEvent.source.ToString(),
				_ => ""
			};
		}

		private void OnStateLoad()
		{
			_stateLoaded = true;
			CountRngCalls();
			UpdateTotalChangesLabel();
		}

		// TAStudio will not call the state load event when it loads a state. That's bad.
		// We need to know when a state is loaded.
		// It might load a state that is 1 frame after the current frame. So we can't use frame count to detect state loads.
		// So we do this.
		private bool _started = false;
		public void OnFrameStart()
		{
			_started = true;
		}

		public void UpdateAfter()
		{
			uint rng = _memory.ReadU32(RNG_ADDR, ARM9.Bus);
			_stateLabel.Text = $"State: 0x{rng:X8}";

			if (!_started) OnStateLoad();
			_started = false;

			if (_stateLoaded)
			{
				_stateLoaded = false;
				return;
			}

			_events.AddRange(_thisFrameEvents);
			_shownEvents.AddRange(_thisFrameEvents.Where(e => _showBoxes[e.source].Checked));
			_eventsListBox.RowCount = _shownEvents.Count;
			if (_autoScrollItem.Checked)
				_eventsListBox.MakeIndexVisible(_shownEvents.Count - 1 + 1);

			int frame = _parent.Emulator.Frame;
			_rngStatePerFrame[frame] = rng;
			_changesPerFrame[frame - 1] = _callsThisFrame;
			if (_hasValidChangeCount)
				_totalChangeCount += _callsThisFrame;
			else if (!TrackingByState && frame == ChangesStartFrame)
				_totalChangeCount = 0;
			UpdateTotalChangesLabel();

			if (simLog.active)
			{
				foreach (RngEvent e in _thisFrameEvents)
					simLog.AddRngEvent(e);
			}

			_consecutiveTiles = 0;
			_callsThisFrame = 0;
			_thisFrameEvents.Clear();
		}

		private void UpdateTotalChangesLabel()
		{
			if (_hasValidChangeCount)
				_changesLabel.Text = $"Changes: {_totalChangeCount}";
			else
				_changesLabel.Text = "Changes: ???";
		}

		private void CountRngCalls()
		{
			if (TrackingByState)
			{
				const int FAST_COUNT = 10000;
				const int LONG_COUNT = 1000000;
				
				uint current = _memory.ReadU32(RNG_ADDR, ARM9.Bus);

				int count = NumberGenerator.CountRngCalls(_changesStartState, current, FAST_COUNT);
				if (count == -1)
				{
					count = NumberGenerator.CountRngCalls(current, _changesStartState, FAST_COUNT);
					if (count != -1) count = -count;
				}
				if (count == -1) count = NumberGenerator.CountRngCalls(_changesStartState, current, LONG_COUNT);
				if (count == -1)
				{
					count = NumberGenerator.CountRngCalls(current, _changesStartState, LONG_COUNT);
					if (count != -1) count = -count;
				}

				if (count == -1)
					_hasValidChangeCount = false;
				else
				{
					_totalChangeCount = count;
					_hasValidChangeCount = true;
				}
			}
			else
			{
				if (_parent.Emulator.Frame < ChangesStartFrame)
					_hasValidChangeCount = false;
				else if (_rngStatePerFrame.TryGetValue(ChangesStartFrame, out uint rng))
				{
					_totalChangeCount = NumberGenerator.CountRngCalls(rng, _memory.ReadU32(RNG_ADDR, ARM9.Bus));
					_hasValidChangeCount = true;
				}
				else
					_hasValidChangeCount = false;
			}
		}
	}
}
