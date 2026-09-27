using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

using BizHawk.Client.Common;
using BizHawk.Client.EmuHawk;
using BizHawk.Emulation.Common;

namespace Deets_NSMB
{
	internal class RngForm : Form
	{
		private enum RngSource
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

			EnemyStart,
			HammerBro,
			Skeeter,
			Broozer,
			BowserJr,
			PokeyBoss,
		};

		private class RngEvent
		{
			public required RngSource source;
			public required string result;
			public required int frame;
			public byte[]? stack;
		}

		private const uint RNG_ADDR = 0x02088A68;

		private IMemoryApi _memory;
		private IDebuggable _core;

		private List<RngEvent> _events = new();
		private List<RngEvent> _shownEvents = new();
		private List<RngEvent> _thisFrameEvents = new();

		private Label _stateLabel;
		private Dictionary<RngSource, CheckBox> _showBoxes;
		private List<CheckBox> _enemyBoxes;
		private bool _suspendCheckEvents = false;

		private InputRoll _eventsListBox;
		private ContextMenuStrip _eventsContextMenu;

		private const string COL_SOURCE = "source";
		private const string COL_RESULT = "result";
		private const string COL_FRAME = "frame";

		private IMemoryCallback? _callback;

		public RngForm(IMemoryApi memory, IDebuggable core)
		{
			_memory = memory;
			_core = core;

			Text = "RNG Deets";
			ClientSize = new(400, 220);

			_stateLabel = new()
			{
				Location = new(5, 5),
				Text = $"State: 0x{_memory.ReadU32(RNG_ADDR, ARM9.Bus):X8}",
				AutoSize = true,
			};
			Controls.Add(_stateLabel);

			Panel showPanel = new()
			{
				Location = new(0, _stateLabel.Bottom + 2),
				Size = new(128, 99),
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left,
				Padding = new(3),
				AutoScroll = true,
			};
			showPanel.Height = this.ClientSize.Height - this.Padding.Bottom - showPanel.Top;
			Controls.Add(showPanel);
			Label showLabel = new()
			{
				Location = new(5, 5),
				Text = "Show:",
				AutoSize = true,
			};
			showPanel.Controls.Add(showLabel);
			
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
				showPanel.Controls.Add(box);

				boxY += box.Height + 3; // access Height AFTER adding the control
				return box;
			}

			CheckBox allBox = new() { Text = "All", Location = new(boxX, boxY), AutoSize = true };
			showPanel.Controls.Add(allBox);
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

			CheckBox allEnemyBox = MakeCheckbox(RngSource.EnemyStart);
			allEnemyBox.Text = "All enemies";
			_enemyBoxes = new();
			boxX += 14;
			_enemyBoxes.Add(MakeCheckbox(RngSource.HammerBro));
			_enemyBoxes.Add(MakeCheckbox(RngSource.Skeeter));
			_enemyBoxes.Add(MakeCheckbox(RngSource.Broozer));
			_enemyBoxes.Add(MakeCheckbox(RngSource.BowserJr));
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

			Panel eventsPanel = new()
			{
				Location = new(showPanel.Right + 2, 0),
				Size = new(99, 99),
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
				Padding = new(3),
			};
			eventsPanel.Width = this.ClientSize.Width - this.Padding.Right - eventsPanel.Left;
			eventsPanel.Height = this.ClientSize.Height - this.Padding.Bottom - eventsPanel.Top;
			Controls.Add(eventsPanel);

			Label eventsLabel = new()
			{
				Location = new(5, 5),
				Text = "Events",
				AutoSize = true,
			};
			eventsPanel.Controls.Add(eventsLabel);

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
			_eventsListBox.Height = eventsPanel.Height - eventsPanel.Padding.Bottom - _eventsListBox.Top;
			_eventsListBox.Width = eventsPanel.Width - eventsPanel.Padding.Right - _eventsListBox.Left;
			_eventsListBox.QueryRowBkColor += (InputRoll _, int _, ref Color output) => output = Color.White;
			_eventsListBox.AllColumns.Add(new(COL_SOURCE, 88, COL_SOURCE));
			_eventsListBox.AllColumns.Add(new(COL_FRAME, 60, COL_FRAME));
			_eventsListBox.AllColumns.Add(new(COL_RESULT, 96, COL_RESULT));
			_eventsListBox.QueryItemText += _eventsListBox_QueryItemText;
			_eventsListBox.SelectedIndexChanged += _eventsListBox_SelectedIndexChanged;
			eventsPanel.Controls.Add(_eventsListBox);

			_eventsContextMenu.Items.Add("Clear", null, (_, _) =>
			{
				_events.Clear();
				_shownEvents.Clear();
				_eventsListBox.RowCount = 0;
			});

			Engage();

			this.FormClosed += (_, _) => Disengage();

			_showBoxes[RngSource.Jump].Checked = true;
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
		}

		private void Disengage()
		{
			if (_callback == null) return;
			_core.MemoryCallbacks.Remove(_callback);
			_callback = null;
		}

		private int _callsToSkip = 0;
		private int _consecutiveTiles = 0;
		private uint? TheRngHook(uint addr, uint value, uint flags)
		{
			if (_callsToSkip > 0)
			{
				_callsToSkip--;
				return null;
			}

			var registers = _core.GetCpuFlagsAndRegisters();
			uint lr = (uint)registers["ARM9 r14"].Value;
			uint sp = (uint)registers["ARM9 r13"].Value;
			uint raw = (uint)registers["ARM9 r1"].Value; // the hook is on RNG write, which is str r1, [r0]

			RngSource source = RngSource.Invalid;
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
				if (_consecutiveTiles > 1)
				{
					_thisFrameEvents[_thisFrameEvents.Count - 1].result = $"{_consecutiveTiles} tiles/calls";
					return null;
				}
			}
			else if (nextReturn == 0x20B6600)
			{
				source = RngSource.Background;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 128)} / {127}";
			}
			else if (nextReturn == 0x215C4A8 /* no mega */)
			{
				source = RngSource.RedBlockItem;
				bool allowMini = _memory.ReadByte(0x02088c18, ARM9.Bus) != 0;
				bool allowMega = (uint)registers["ARM9 r4"].Value == 1;
				NumberGenerator.RedBlockItemResult itemResult = NumberGenerator.RedBlockItem(raw, allowMega, allowMini);
				result = $"{itemResult.item}";
				if (itemResult.didExtraRng)
				{
					result += " (2 calls)";
					_callsToSkip = 1;
				}
			}
			else if (nextReturn == 0x215DE24)
			{
				source = RngSource.HammerBroItem;
				uint bro = (uint)registers["ARM9 r5"].Value;
				bool allowMega = _memory.ReadU16(bro + 0x5b4, ARM9.Bus) != 0;
				result = NumberGenerator.HammerBroItem(raw, allowMega).ToString();
			}
			else if (nextReturn is 0x20E49F4 or 0x20E4A10 or 0x20E49D4 or 0x20E49BC or 0x020E48CC or 0x20D54B4)
			{
				source = RngSource.BrokenBlock;
				result = "14 calls per block";
				_callsToSkip = 13;
			}
			else if (nextReturn == 0x210E918)
			{
				source = RngSource.Throw;
				result = "";
			}
			else if (nextReturn is 0x218A63C /* ? */ or 0x218A794 /* ? */)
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
				_callsToSkip = 1; // 217E3CC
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
				result = ((char)(((byte)'A') + raw)).ToString();
			}
			else if (nextReturn == 0x20F992C)
			{
				source = RngSource.ScreenShake;
				result = $"{NumberGenerator.GetStandardRandomResult(raw, 8)} / 7";
			}

			_thisFrameEvents.Add(new()
			{
				frame = (_core as IEmulator)!.Frame,
				result = result,
				source = source,
				stack = _memory.ReadByteRange(sp, 0x100, ARM9.Bus).ToArray(),
			});
			if (source != RngSource.Tile) _consecutiveTiles = 0;
			return null;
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

		public void UpdateAfter()
		{
			_events.AddRange(_thisFrameEvents);
			_shownEvents.AddRange(_thisFrameEvents.Where(e => _showBoxes[e.source].Checked));
			_eventsListBox.RowCount = _shownEvents.Count;
			_thisFrameEvents.Clear();

			_stateLabel.Text = $"State: 0x{_memory.ReadU32(RNG_ADDR, ARM9.Bus):X8}";

			_consecutiveTiles = 0;
			_callsToSkip = 0;
		}
	}
}
