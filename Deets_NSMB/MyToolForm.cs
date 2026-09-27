using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows.Forms;

using BizHawk.Client.Common;
using BizHawk.Client.EmuHawk;
using BizHawk.Emulation.Common;

using LibNW;

namespace Deets_NSMB
{
	[ExternalTool("Deets_NSMB")]
	internal partial class MyToolForm : ToolFormBase, IExternalToolForm
	{
		protected override string WindowTitleStatic => "Deets for NSMB";

		[RequiredApi]
		public IGuiApi Gui { get; set; } = null!;

		[RequiredApi]
		public IMemoryApi Memory { get; set; } = null!;

		[RequiredService]
		public IEmulator Emulator { get; set; } = null!;

		[RequiredService]
		public IDebuggable DebugCore { get; set; } = null!;

		private JsonObject _config;

		private class ObjectForListBox
		{
			public required Instance obj;
			public required string description;
			public required uint guid;
			public required int spawnFrame;

			public override string ToString() => description;
		}

		private SortedDictionary<uint, Instance> _objects = new();

		private List<ObjectDeetsForm> _forms = new();

		private BasicWatchesData? _currentWatchData;
		private Dictionary<int, BasicWatchesData?> _recordedData = new();
		private Dictionary<int, BasicWatchesData?> _mostRecentData = new();
		private bool _recording = false;

		public MyToolForm()
		{
			_config = JsonNode.Parse(File.ReadAllText("../ExternalTools/deets_nsmb_config.json"))?.AsObject() ?? throw new Exception();
			string nsmb_lib = (string?)_config["nsmb_lib"] ?? throw new Exception();

			InitializeComponents();

			ActorFunctions.Add((int)ObjectClassID.SnowBank, ProcessSnowBank);
		}

		private void ObjectsListBox_DoubleClick(object sender, EventArgs e)
		{
			Instance? obj = (_objectsListBox.SelectedItem as ObjectForListBox)?.obj;
			if (obj == null) return;
			ObjectDeetsForm form = new(obj, G.Library, Memory);
			_forms.Add(form);
			form.FormClosed += (_, _) => _forms.Remove(form);
			form.Show();
		}

		private Dictionary<int, CamData> _camData = new();

		private void GetGeneralGameInfo()
		{
			fx32 camX = (fx32)StructReader.Get("Stage::cameraX.0", Memory, G.Symbols).GetInstance();
			fx32 camY = (fx32)StructReader.Get("Stage::cameraY.0", Memory, G.Symbols).GetInstance();
			fx32 camScale = (fx32)StructReader.Get("Stage::cameraScale.0", Memory, G.Symbols).GetInstance();

			_camData[Emulator.Frame] = new()
			{
				frame = Emulator.Frame,
				x = camX,
				y = camY,
				scale = camScale,
			};
		}

		private CamData GetDelayedCameraData()
		{
			if (_camData.TryGetValue(Emulator.Frame - 2, out CamData cam)) return cam;
			else return CamData.Empty;
		}

		private void ReadObjectsList()
		{
			// Idk why the list is called render or Process
			ReadInfo list_ri = StructReader.Get("Game::renderProcess", Memory, G.Symbols);
			if (list_ri.error != null) return;
			Instance list = list_ri.GetInstance();

			Instance firstNode = list.Get("first") ?? throw new NullReferenceException();

			Instance node = firstNode;
			SortedDictionary<uint, Instance> thisFrameObjects = new();
			while (Memory.ReadU32(node.address, ARM9.Bus) != 0)
			{
				Instance obj = node.Get("base.0")!;
				uint guid = (uint)obj.Get("guid")!;
				thisFrameObjects.Add(guid, obj);
				node = node.Get("next")!;
			}

			// spawn checks
			List<Instance> spawnedObjects = new();
			List<Instance> despawnedObjects = new();
			foreach (var kvp in thisFrameObjects.Where(i => !_objects.ContainsKey(i.Key)))
			{
				spawnedObjects.Add(kvp.Value);

				Instance obj = kvp.Value;
				uint guid = kvp.Key;
				int objType = (int)obj.Get("type")!;
				string description;
				if (objType == 2)
				{
					int objClassId = (int)kvp.Value.Get("id")!;
					if (Enum.IsDefined(typeof(ObjectClassID), objClassId))
						description = $"{guid}: actor, {Enum.GetName(typeof(ObjectClassID), objClassId)} at {obj.address:X}";
					else
						description = $"{guid}: actor, {objClassId} at {obj.address:X}";
				}
				else
					description = $"{guid}: {objType} at {obj.address:X}";

				_objectsListBox.Items.Add(new ObjectForListBox()
				{
					description = description,
					guid = guid,
					obj = obj,
					spawnFrame = Emulator.Frame,
				});
			}
			foreach (var kvp in _objects.Where(i => !thisFrameObjects.ContainsKey(i.Key)))
			{
				despawnedObjects.Add(kvp.Value);
			}
			_objects = thisFrameObjects;

			for (int i = 0; i < _objectsListBox.Items.Count; i++)
			{
				if (!_objects.ContainsKey(((ObjectForListBox)_objectsListBox.Items[i]).guid))
				{
					_objectsListBox.Items.RemoveAt(i);
					i--;
				}
			}

			// process
			foreach (var kvp in _objects)
			{
				Instance obj = kvp.Value;
				uint guid = kvp.Key;
				int objType = (int)obj.Get("type")!;
				if (objType == 2)
				{
					// actor
					Instance actor = kvp.Value.Cast(G.Library.GetType("Actor")!);
					int objClassId = (int)kvp.Value.Get("id")!;
					if (ActorFunctions.TryGetValue(objClassId, out Action<Instance> func))
					{
						func(actor);
					}
					else
					{
						ProcessActor(actor);
					}
				}
				else
				{
					// 1: scene, 0: other
				}
			}
		}

		public override void Restart()
		{
			UpdateAfter();
		}

		protected override void UpdateAfter()
		{
			Gui.DrawPixel(-5, -5, Color.Black, DisplaySurfaceID.EmuCore); // BizHawk 2.11.1 bug

			if (Emulator.Frame < 50) return; // hacky way to avoid doing stuff while booting?
			GetGeneralGameInfo();
			CamData cam = GetDelayedCameraData();

			// objects
			ReadObjectsList();
			foreach (ObjectDeetsForm form in _forms)
			{
				if (_objects.TryGetValue(form.guid, out Instance obj))
				{
					int typeId = (int)obj.Get("id")!;
					if (typeId != form.objectType)
						form.UpdateInstance(null);
					else
						form.UpdateInstance(obj);
				}
				else
					form.UpdateInstance(null);

				form.UpdateDeets();
			}
			_currentWatchData = BasicWatchesData.Get(Memory);
			if (_recording) _recordedData[Emulator.Frame] = _currentWatchData;
			_mostRecentData[Emulator.Frame] = _currentWatchData;

			// ghosts
			int frame = Emulator.Frame + (int)_ghostOffsetBox.Value;
			if (_drawMarioBox.Checked && _recordedData.TryGetValue(frame, out BasicWatchesData? recordedData) && recordedData != null)
			{
				G.DrawMario(recordedData.mario, cam, Gui, Color.Red);
			}

			// mario
			if (_currentWatchData != null && _drawMarioBox.Checked)
				G.DrawMario(_currentWatchData.mario, cam, Gui, Color.FromArgb(255, 0, 255, 0));

			// basic deets
			if (_drawBasicWatchesBox.Value == -1) Gui.ClearText();
			else DrawBasicWatches();

			_rngForm?.UpdateAfter();
		}

		private void DrawBasicWatches()
		{
			if (_drawBasicWatchesBox.Value == -1) return;

			// background
			Gui.DrawRectangle(0, 192, 256, 192, null, Color.FromArgb(0x60, 0, 0, 0), DisplaySurfaceID.EmuCore);

			BasicWatchesData? current = _currentWatchData;
			_mostRecentData.TryGetValue(Emulator.Frame - 1, out BasicWatchesData? previous);
			if (_drawBasicWatchesBox.Value == 1)
			{
				int frame = Emulator.Frame + (int)_ghostOffsetBox.Value;
				_recordedData.TryGetValue(frame, out current);
				_recordedData.TryGetValue(frame - 1, out previous);
			}

			int baseY = 192 * 2;
			if (current == null)
			{
				Gui.Text(10, 10 + baseY, "No data");
				return;
			}
			
			previous ??= BasicWatchesData.Empty();
			Gui.Text(10, 10 + baseY, $"X: {BasicWatchBarFormat(current.mario.x, false)} ({BasicWatchBarFormat(current.mario.x - previous.mario.x)})");
			Gui.Text(10, 30 + baseY, $"Y: {BasicWatchBarFormat(current.mario.y, false)} ({BasicWatchBarFormat(current.mario.y - previous.mario.y)})");
			Gui.Text(10, 55 + baseY, $"X Sp: {BasicWatchBarFormat(current.velX)} ({BasicWatchBarFormat(current.velX - previous.velX)})");
			Gui.Text(10, 75 + baseY, $"Y Sp: {BasicWatchBarFormat(current.velY)} ({BasicWatchBarFormat(current.velY - previous.velY)})");

			Gui.Text(10, 100 + baseY, $"Frames: {current.frame}");
		}

		private string BasicWatchBarFormat(fx32 value, bool allowNegative = true)
		{
			int raw = value.ReinterpretInt();
			bool negative = false;
			if (raw < 0 && allowNegative)
			{
				negative = true;
				raw = -raw;
			}
			int whole = (raw >> 12) & 0xf;
			int part = raw & 0xfff;
			return $"{(negative ? "-" : "")}{whole}|{part:D4}".PadLeft(7);

		}
	}
}
