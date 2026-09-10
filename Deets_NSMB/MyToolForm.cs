using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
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

		private ITypeLibrary _typeLibrary;
		private SymbolSet _symbols;

		private JsonObject _config;

		private ListBox ObjectsListBox;
		private class ObjectForListBox
		{
			public Instance obj;
			public string description;
			public override string ToString() => description;

			public ObjectForListBox(Instance obj, string description)
			{
				this.obj = obj;
				this.description = description;
			}
		}

		private Dictionary<uint, Instance> _objects = new();

		private List<ObjectDeetsForm> _forms = new();

		public MyToolForm()
		{
			// must embed the config?
			_config = JsonNode.Parse(File.ReadAllText("../ExternalTools/deets_nsmb_config.json"))?.AsObject() ?? throw new Exception();
			string nsmb_lib = (string?)_config["nsmb_lib"] ?? throw new Exception();
			_typeLibrary = new TypeLibrary(nsmb_lib);

			_symbols = new();
			string symbolsPath = Path.Combine(nsmb_lib, "symbols.txt");
			if (File.Exists(symbolsPath))
				LoadSymbols(symbolsPath);
			else
			{
				symbolsPath = Path.Combine(nsmb_lib, "symbols");
				if (Directory.Exists(symbolsPath))
				{
					foreach (string spath in Directory.GetFiles(symbolsPath, "*", SearchOption.AllDirectories))
						LoadSymbols(spath);
				}
			}

			this.Size = new(280, 330);

			ObjectsListBox = new();
			ObjectsListBox.Location = new(3, 3);
			ObjectsListBox.Size = new(200, 290);
			ObjectsListBox.DoubleClick += ObjectsListBox_DoubleClick;
			Controls.Add(ObjectsListBox);

			ActorFunctions.Add((int)ObjectClassID.QuickSnow, ProcessQuickSnow);

			_camData[0] = new() { frame = -1, x = 0, y = 0, scale = 0 };
			_camData[1] = _camData[0];
			_camData[2] = _camData[0];
		}

		private void ObjectsListBox_DoubleClick(object sender, EventArgs e)
		{
			Instance? obj = (ObjectsListBox.SelectedItem as ObjectForListBox)?.obj;
			if (obj == null) return;
			ObjectDeetsForm form = new(obj, _typeLibrary, Memory);
			_forms.Add(form);
			form.FormClosed += (_, _) => _forms.Remove(form);
			form.Show();
		}

		private void LoadSymbols(string path)
		{
			string[] fileContents = File.ReadAllLines(path);
			foreach (string line in fileContents)
			{
				if (string.IsNullOrWhiteSpace(line)) continue;
				string trimmed = line.Trim();

				string[] parts = trimmed.Split(' ');
				if (parts.Length != 3) throw new Exception($"Invalid symbol line: {trimmed}");

				if (parts[0].StartsWith("0x")) parts[0] = parts[0].Substring(2);
				uint address = Convert.ToUInt32(parts[0], 16);

				FieldType type = _typeLibrary.GetType(parts[2]) ?? throw new Exception($"Unknown type {parts[2]}");
				_symbols.Add(parts[1], new Field() {
					name = parts[1],
					offset = address,
					type = type
				});
			}
		}

		private class CamData
		{
			public required fx32 x;
			public required fx32 y;
			public required fx32 scale;
			public required int frame;

			public Rectangle TransformToEmuSurface(fx32 x, fx32 y, fx32 width, fx32 height)
			{
				if (scale.ReinterpretInt() == 0) return new(0, 0, 0, 0);
				// width and height are minus 1 because BizHawk does +1 for all sizes
				return new(
					x: ((x - this.x) / scale).Truncate(),
					y: ((-y - this.y) / scale).Truncate(),
					width: (width * 2.0 / scale).Truncate() - 1,
					height: (height * 2.0 / scale).Truncate() - 1);
			}

			public Point TransformToEmuSurface(fx32 x, fx32 y)
			{
				if (scale.ReinterpretInt() == 0) return new(0, 0);
				return new(
					x: ((x - this.x) / scale).Truncate(),
					y: ((-y - this.y) / scale).Truncate());
			}
		}
		private CamData[] _camData = new CamData[3];

		private void GetGeneralGameInfo()
		{
			fx32 camX = (fx32)StructReader.Get("Stage::cameraX.0", Memory, _symbols).GetInstance();
			fx32 camY = (fx32)StructReader.Get("Stage::cameraY.0", Memory, _symbols).GetInstance();
			fx32 camScale = (fx32)StructReader.Get("Stage::cameraScale", Memory, _symbols).GetInstance();

			_camData[0] = _camData[1];
			_camData[1] = _camData[2];
			_camData[2] = new()
			{
				frame = Emulator.Frame,
				x = camX,
				y = camY,
				scale = camScale,
			};
		}

		private CamData GetDelayedCameraData()
		{
			if (_camData[0].frame != -1) return _camData[0];
			if (_camData[1].frame != -1) return _camData[1];
			return _camData[2];
		}

		private void ReadObjectsList()
		{
			// Idk why the list is called render or Process
			ReadInfo list_ri = StructReader.Get("Game::renderProcess", Memory, _symbols);
			if (list_ri.error != null) return;
			Instance list = list_ri.GetInstance();

			Instance firstNode = list.Get("first") ?? throw new NullReferenceException();

			Instance node = firstNode;
			Dictionary<uint, Instance> thisFrameObjects = new();
			while (Memory.ReadU32(node.address, ARM9.Bus) != 0)
			{
				Instance obj = node.Get("base.0")!;
				thisFrameObjects.Add(obj.address, obj);
				node = node.Get("next")!;
			}

			// spawn checks
			List<Instance> spawnedObjects = new();
			List<Instance> despawnedObjects = new();
			foreach (var kvp in thisFrameObjects)
				if (!_objects.ContainsKey(kvp.Key)) spawnedObjects.Add(kvp.Value);
			foreach (var kvp in _objects)
				if (!thisFrameObjects.ContainsKey(kvp.Key)) despawnedObjects.Add(kvp.Value);
			_objects = thisFrameObjects;
			ObjectsListBox.Items.Clear();

			// process
			foreach (var kvp in _objects)
			{
				int objType = (int)kvp.Value.Get("type")!;
				if (objType == 2)
				{
					// actor
					Instance actor = kvp.Value.Cast(_typeLibrary.GetType("Actor")!);
					int objClassId = (int)kvp.Value.Get("id")!;
					if (ActorFunctions.TryGetValue(objClassId, out Action<Instance> func))
					{
						func(actor);
					}
					else
					{
						ProcessActor(actor);
					}

					if (Enum.IsDefined(typeof(ObjectClassID), objClassId))
						ObjectsListBox.Items.Add(new ObjectForListBox(kvp.Value, $"actor, {Enum.GetName(typeof(ObjectClassID), objClassId)} at {kvp.Key:X}"));
					else
						ObjectsListBox.Items.Add(new ObjectForListBox(kvp.Value, $"actor, {objClassId} at {kvp.Key:X}"));
				}
				else
				{
					// 1: scene, 0: other
					ObjectsListBox.Items.Add(new ObjectForListBox(kvp.Value, $"{objType} at {kvp.Key:X}"));
				}
			}
		}

		public override void Restart()
		{
			UpdateAfter();
		}

		protected override void UpdateAfter()
		{
			Gui.DrawPixel(-5, -5, Color.Black); // BizHawk 2.11.1 bug

			if (Emulator.Frame < 50) return; // hacky way to avoid doing stuff while booting?
			GetGeneralGameInfo();

			ReadObjectsList();

			foreach (ObjectDeetsForm form in _forms)
			{
				form.UpdateDeets();
			}
		}
	}
}
