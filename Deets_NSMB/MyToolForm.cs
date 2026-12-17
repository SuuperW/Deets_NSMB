using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows.Forms;

using BizHawk.Client.Common;
using BizHawk.Client.EmuHawk;
using BizHawk.Common.CollectionExtensions;
using BizHawk.Emulation.Common;

using LibNW;

namespace Deets_NSMB
{
	[ExternalTool("Deets_NSMB")]
	internal partial class MyToolForm : ToolFormBase, IExternalToolForm, IToolFormAutoConfig
	{
		protected override string WindowTitleStatic => "Deets for NSMB";

		[RequiredApi]
		public IGuiApi Gui
		{
			get => _gui;
			set
			{
				_gui = value;
				_overlayViewport.gui = _gui;
			}
		}
		private IGuiApi _gui = null!;

		[RequiredApi]
		public IMemoryApi Memory
		{
			get => G.Memory;
			set => G.Memory = value;
		}

		[RequiredService]
		public IEmulator Emulator { get; set; } = null!;

		[RequiredService]
		public IDebuggable DebugCore { get; set; } = null!;

		[RequiredApi]
		public IEmuClientApi ClientApi { get; set; } = null!;

		[ConfigPersist]
		public string SettingsJson
		{
			get => Settings.ToJson();
			set
			{

			}
		}
		public NSMB_Deets_Settings Settings { get; set; } = new();

		public class NSMB_Deets_Settings
		{
			public string? lastGhostPath;

			public string ToJson()
			{
				JsonObject json = new();
				json["lastGhostPath"] = lastGhostPath;
				return json.ToJsonString();
			}

			public NSMB_Deets_Settings FromJson(string jsonStr)
			{
				JsonNode? jsonN = JsonNode.Parse(jsonStr);
				if (jsonN == null || jsonN is not JsonObject json) return new();
				
				NSMB_Deets_Settings ret = new();
				ret.lastGhostPath = (string)json["lastGhostPath"]!;

				return ret;
			}
		}

		private JsonObject _config;

		public TAStudio? TAStudio => Tools.TAStudio;

		private ObjectForListBox? SelectedItem
		{
			get
			{
				if (_selectedObjectIds.Count == 0) return null;
				string id = _selectedObjectIds[0];
				return _displayedObjects.FirstOrDefault(o => o.id == id);
			}
		}

		private ObjectForListBox? HoveredItem
		{
			get
			{
				if (_objectsListBox.CurrentCell?.RowIndex == null) return null;
				int index = _objectsListBox.CurrentCell.RowIndex.Value;
				if (index < 0 || index >= _displayedObjects.Count) return null;
				return _displayedObjects[index];
			}
		}

		private class ObjectForListBox
		{
			public required Instance obj;
			public required string id;
			public required int spawnFrame;
			public required string type;

			private static readonly char[] prefixes = [ 'P', 'o', 's', 'g' ];

			public static int Compare(ObjectForListBox a, ObjectForListBox b)
			{
				int ia = prefixes.IndexOf(a.id[0]);
				int ib = prefixes.IndexOf(b.id[0]);
				int letterCompare = ia.CompareTo(ib);
				if (letterCompare != 0) return letterCompare;
				int iua = a.id.IndexOf('_'); if (iua == -1) iua = a.id.Length;
				int iub = b.id.IndexOf('_'); if (iub == -1) iub = b.id.Length;
				if (!int.TryParse(a.id.Substring(1, iua - 1), out int na) || !int.TryParse(b.id.Substring(1, iub - 1), out int nb))
					return 0;
				return na.CompareTo(nb);
			}
		}

		private SortedDictionary<string, Instance> _objects = new();
		private List<ObjectForListBox> _displayedObjects = new();
		private List<string> _selectedObjectIds = new();

		private List<ObjectDeetsForm> _forms = new();

		private BasicWatchesData? _currentWatchData;
		private Recording _recordedData = new();
		private Recording _mostRecentData = new();
		private bool _recording = false;

		private GameOverlayViewport _overlayViewport = new() { gui = null! /* BizHawk's dumb dependency injection system. */ };

		private int _lastFrame = -1;
		private bool _isFrameAdvance = false;
		private int _startLevelFrame = -1;

		private int _mainFormScroll = 0;

		public MyToolForm()
		{
			_config = JsonNode.Parse(File.ReadAllText("../ExternalTools/deets_nsmb_config.json"))?.AsObject() ?? throw new Exception();
			string nsmb_lib = (string?)_config["nsmb_lib"] ?? throw new Exception();

			InitializeComponents();

			this.FormClosed += (_, _) => Disengage();
		}

		private bool _engaged = false;
		private void Engage()
		{
			if (_engaged) return;

			Gui.AddDrawCallback(Draw);
			_engaged = true;

			(MainForm as Form)!.MouseWheel += OnMainFormScroll;
		}

		private void OnMainFormScroll(object sender, MouseEventArgs e)
		{
			_mainFormScroll -= e.Delta / 120;
			_mainFormScroll = Math.Max(_mainFormScroll, 0);
			Redraw();
		}

		private void Disengage()
		{
			if (!_engaged) return;

			Gui.RemoveDrawCallback(Draw);
			_engaged = false;

			(MainForm as Form)!.MouseWheel -= OnMainFormScroll;
		}

		private void ObjectsListBox_DoubleClick(object sender, EventArgs e)
		{
			if (!_objectsListBox.AnyRowsSelected) return;
			ObjectForListBox boxObj = _displayedObjects[_objectsListBox.FirstSelectedRowIndex];
			Instance obj = boxObj.obj;

			ObjectDeetsForm form = new(obj, G.Library, Memory);
			_forms.Add(form);
			form.FormClosed += (_, _) => _forms.Remove(form);
			form.Show();
		}

		private Dictionary<int, CamData> _camData = new();

		private void GetGeneralGameInfo()
		{
			G.InLevel = (int)G.Get("Scene::currentSceneID") == 3;

			fx32 camX = (fx32)G.Get("Stage::cameraX.0");
			fx32 camY = (fx32)G.Get("Stage::cameraY.0");
			fx32 camScale = (fx32)G.Get("Stage::cameraScale.0");

			_camData[Emulator.Frame] = new()
			{
				frame = Emulator.Frame,
				x = camX,
				y = camY,
				scale = camScale,
				wrapX = (uint)((fx32)G.Get("Game::wrapX")).ReinterpretInt(),
			};

			_currentWatchData = BasicWatchesData.Get(Memory);
			G.ActorFrame = _currentWatchData?.actorFrame ?? -1;

			Instance mainSave = StructReader.Get("Save::mainSave", Memory, G.Symbols).GetInstance() ?? throw new Exception("No symbol Save::mainSave");
			uint world = (uint)mainSave.Get("currentWorld")!;
			uint level = (uint)mainSave.Get("currentWorldmapNode")!;
			uint area = (uint)G.Get("Stage::areaId");
			G.StageAndAreaId = level | (world << 8) | (area << 12);
		}

		private CamData GetDelayedCameraData()
		{
			if (_camData.TryGetValue(Emulator.Frame - 2, out CamData cam)) return cam;
			else return CamData.Empty;
		}

		private void ReadObjectsList()
		{
			SortedDictionary<string, Instance> thisFrameObjects = new();
			HashSet<uint> objAddrs = new();

			void GetObjectsFromList(Instance list)
			{
				Instance firstNode = list.Get("first") ?? throw new NullReferenceException();
				Instance node = firstNode;
				while (Memory.ReadU32(node.address, ARM9.Bus) != 0)
				{
					Instance obj = node.Get("base.0")!;
					node = node.Get("next")!;
					if (objAddrs.Contains(obj.address)) continue;

					thisFrameObjects.Add(G.GetObjectId(obj), obj);
					objAddrs.Add(obj.address);
				}
			}

			ReadInfo list_ri = StructReader.Get("Game::renderProcess", Memory, G.Symbols);
			if (list_ri.error != null) return;
			GetObjectsFromList(list_ri.GetInstance());
			Instance executeList = StructReader.Get("Game::executeProcess", Memory, G.Symbols).GetInstance();
			GetObjectsFromList(executeList);

			bool anySpawn = false;
			// spawn
			foreach (var kvp in thisFrameObjects.Where(i => !_objects.ContainsKey(i.Key)))
			{
				anySpawn = true;
				Instance obj = kvp.Value;
				string? objTypeName = G.GetBaseSupertypeName(obj);
				if (objTypeName == null)
				{
					int objType = (int)obj.Get("type")!;
					if (objType == 2)
						objTypeName =  $"actor_{(int)obj.Get("id")!}";
					else if (objType == 1)
						objTypeName = "'scene'";
					else
						objTypeName = "unknown";
				}
				_displayedObjects.Add(new ObjectForListBox()
				{
					id = kvp.Key,
					obj = obj,
					spawnFrame = _isFrameAdvance ? Emulator.Frame : -1,
					type = objTypeName,
				});
				if (_rngForm?.simLog.active == true)
					_rngForm.simLog.AddSpawn(obj, _currentWatchData?.actorFrame ?? -1);
			}
			// despawn
			foreach (var kvp in _objects.Where(i => !thisFrameObjects.ContainsKey(i.Key)))
			{
				anySpawn = true;
				_displayedObjects.RemoveAll(o =>
				{
					bool remove = o.id == kvp.Key;
					if (remove && _rngForm?.simLog.active == true)
						_rngForm.simLog.AddDespawn(o.type, _currentWatchData?.actorFrame ?? -1);
					return remove;
				});
			}
			_objects = thisFrameObjects;

			// double be sure we don't have stale objects in the list
			int staleCount = _displayedObjects.RemoveAll(o => !thisFrameObjects.ContainsKey(o.id));
			Debug.Assert(staleCount == 0, "Object display list had stale object(s).");

			// display list
			if (anySpawn)
			{
				_displayedObjects.Sort(ObjectForListBox.Compare);
				_suspendSelection = true;
				_objectsListBox.RowCount = _displayedObjects.Count;
				_objectsListBox.DeselectAll();
				foreach (string id in _selectedObjectIds)
				{
					int index = _displayedObjects.FindIndex(o => o.id == id);
					if (index != -1)
						_objectsListBox.SelectRow(index, true);
				}
				_suspendSelection = false;
			}
		}

		public override void Restart()
		{
			Disengage();

			_selectedObjectIds.Clear();
			_displayedObjects.Clear();
			_objects.Clear();

			foreach (ObjectDeetsForm form in _forms.ToList())
			{
				form.Close();
				form.Dispose();
			}
			_forms.Clear();

			_objectsListBox.RowCount = 0;

			_rngForm?.Close();
			_rngForm = null;

			Engage();

			UpdateAfter();
		}

		protected override void UpdateBefore()
		{
			try
			{
				_rngForm?.OnFrameStart();
			}
			catch (Exception ex)
			{
				ClientApi.Pause();
				MessageBox.Show(text: ex.ToString() + "\n" + ex.StackTrace, caption: "NSMB Deets Exception!");
			}
		}

		protected override void UpdateAfter()
		{
			try
			{
				UpdateAfterInternal();
			}
			catch (Exception ex)
			{
				ClientApi.Pause();
				MessageBox.Show(text: ex.ToString() + "\n" + ex.StackTrace, caption: "NSMB Deets Exception!");
			}
		}

		private void UpdateAfterInternal()
		{
			if (Emulator.Frame < 50) return; // hacky way to avoid doing stuff while booting?

			_isFrameAdvance = Emulator.Frame == _lastFrame + 1;
			_lastFrame = Emulator.Frame;

			GetGeneralGameInfo();

			_overlayViewport.cam = GetDelayedCameraData();

			// objects (this updates G.InLevel)
			bool wasInLevel = G.InLevel;
			ReadObjectsList();
			foreach (ObjectDeetsForm form in _forms)
			{
				if (_objects.TryGetValue(form.objectId, out Instance obj))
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

			if (G.InLevel)
			{
				Instance mainSave = StructReader.Get("Save::mainSave", Memory, G.Symbols).GetInstance() ?? throw new Exception("No symbol Save::mainSave");
				uint world = (uint)mainSave.Get("currentWorld")!;
				uint level = (uint)mainSave.Get("currentWorldmapNode")!;
				uint checkpoint = (uint)G.Get("Game::startAtCheckpoint")! == 0 ? 0u : 1u;
				uint flags = (uint)mainSave.Get($"nodeFlags.{world * 25 + level}")!; // idk why it's not array of arrays
				uint currentLevel = level | (world << 8) | (checkpoint << 16) | (flags << 24);
				if (G.CurrentLevelForRecording != currentLevel)
				{
					G.CurrentLevelForRecording = currentLevel;
				}
			}

			if (_isFrameAdvance && !wasInLevel && G.InLevel)
				_startLevelFrame = Emulator.Frame;
			else if (!G.InLevel)
				_startLevelFrame = -1;

			if (_currentWatchData != null)
			{
				if (_recording) _recordedData.Set(G.CurrentLevelForRecording, _currentWatchData);
				_mostRecentData.Set(G.CurrentLevelForRecording, _currentWatchData);
			}

			//if (_drawBasicWatchesBox.Value == -1) Gui.ClearText();
			//Draw();

			_rngForm?.UpdateAfter();
		}

		private void Redraw()
		{
			if (!MainForm.EmulatorPaused) return;

			Gui.Draw();
			//Gui.ClearGraphics(DisplaySurfaceID.EmuCore);
			//Gui.ClearGraphics(DisplaySurfaceID.Client);
			//Gui.ClearText();
			//Draw();
		}

		private void Draw()
		{
			try
			{
				DrawInternal();
			}
			catch (Exception ex)
			{
				ClientApi.Pause();
				MessageBox.Show(text: ex.ToString() + "\n" + ex.StackTrace, caption: "NSMB Deets Exception!");
			}
		}

		private void DrawInternal()
		{
			if (G.InLevel && _currentWatchData != null)
			{
				// objects
				if (_drawObjectsBox.Checked)
				{
					foreach (ObjectForListBox obj in _displayedObjects)
					{
						int objType = (int)obj.obj.Get("type")!;
						if (objType == 2) // actor
						{
							Instance actor = obj.obj.Cast(G.Library.GetType("Actor")!);
							bool selected = _selectedObjectIds.Contains(obj.id) || obj == HoveredItem;
							if (selected)
								G.DrawActor(actor, _overlayViewport, Color.White);
							else
								G.DrawActor(actor, _overlayViewport);
						}
					}
				}

				// ghosts
				int frame = _currentWatchData.sceneFrame + (int)_ghostOffsetBox.Value;
				if (_drawMarioBox.Checked && _recordedData.TryGet(G.CurrentLevelForRecording, frame, out BasicWatchesData recordedData))
				{
					G.DrawMario(recordedData.mario, _overlayViewport, Color.Red);
				}

				// mario
				if (_currentWatchData != null && _drawMarioBox.Checked)
					G.DrawMario(_currentWatchData.mario, _overlayViewport, Color.FromArgb(255, 0, 255, 0));

				// basic deets
				DrawBasicWatches();

				// object deets
				int baseY = 192 * Config!.GetWindowScaleFor(Emulator.SystemId) + 130;
				int baseX = 5 * Config!.GetWindowScaleFor(Emulator.SystemId);
				const int LINE_HEIGHT = 18;
				int y = baseY - _mainFormScroll * LINE_HEIGHT;
				bool anyDrawAttempt = false;
				foreach (string id in _selectedObjectIds)
				{
					ObjectForListBox? boxObj = _displayedObjects.FirstOrDefault(o => o.id == id);
					if (boxObj == null) continue;
					anyDrawAttempt = true;
					Instance obj = boxObj.obj;
					if (y >= baseY) Gui.Text(10, y, boxObj.type);
					y += LINE_HEIGHT;

					int distY = y;

					int objType = (int)obj.Get("type")!;
					if (objType == 2) // actor
					{
						obj = obj.Cast(G.Library.GetType("Actor")!);

						ObjectForListBox? otherObj = null;
						if (_selectedObjectIds.Count == 1)
						{
							otherObj = _displayedObjects.Find(o => o.id == "P1");
						}
						else if (_selectedObjectIds.Count == 2)
						{
							string otherId = _selectedObjectIds.FirstOrDefault(i => i != id);
							otherObj = _displayedObjects.FirstOrDefault(o => o.id == otherId);
						}
						if (otherObj != null)
						{
							int otherObjType = (int)otherObj.obj.Get("type")!;
							if (otherObjType == 2)
							{
								List<string> distLines = G.GetActorDistanceText(obj, otherObj.obj.Cast(G.Library.GetType("Actor")!));
								foreach (string line in distLines)
								{
									if (distY >= baseY) Gui.Text(baseX + 270, distY, line);
									distY += LINE_HEIGHT;
								}
							}
						}

						List<string> lines = G.GetActorText(obj);
						foreach (string line in lines)
						{
							if (y >= baseY) Gui.Text(baseX, y, line);
							y += LINE_HEIGHT;
						}
					}

					if (distY > y) y = distY;
					y += 4;
				}
				if (y - LINE_HEIGHT * 2 < baseY && anyDrawAttempt)
				{
					Gui.Text(baseX, Math.Max(y, baseY), "^^^");
				}
			}
		}

		private void DrawBasicWatches()
		{
			if (_drawBasicWatchesBox.Value == -1) return;
			int baseY = 192 * 2;
			if (_currentWatchData == null)
			{
				Gui.Text(10, 10 + baseY, "No data");
				return;
			}

			// background
			Gui.DrawRectangle(0, 192, 256, 192, null, Color.FromArgb(0x60, 0, 0, 0), DisplaySurfaceID.EmuCore);

			BasicWatchesData? current = null, previous = null;
			if (_drawBasicWatchesBox.Value == 0)
			{
				// Mario
				current = _currentWatchData;
				_mostRecentData.TryGet(G.CurrentLevelForRecording, current.sceneFrame - 1, out previous);
			}
			else if (_drawBasicWatchesBox.Value == 1)
			{
				// recorded
				int frame = _currentWatchData.sceneFrame + (int)_ghostOffsetBox.Value;
				_recordedData.TryGet(G.CurrentLevelForRecording, frame, out current);
				_recordedData.TryGet(G.CurrentLevelForRecording, frame - 1, out previous);
			}

			if (current == null)
			{
				Gui.Text(10, 10 + baseY, "No data");
				return;
			}
			
			previous ??= BasicWatchesData.Empty();
			Gui.Text(10, 10 + baseY, $"X: {G.BasicWatchBarFormat(current.mario.x, false)} ({(current.mario.x - previous.mario.x).BarString(),7})");
			Gui.Text(10, 30 + baseY, $"Y: {G.BasicWatchBarFormat(current.mario.y, false)} ({(current.mario.y - previous.mario.y).BarString(),7})");
			Gui.Text(10, 55 + baseY, $"X Sp: {current.velX.BarString(),7} ({(current.velX - previous.velX).BarString(),7})");
			Gui.Text(10, 75 + baseY, $"Y Sp: {current.velY.BarString(),7} ({(current.velY - previous.velY).BarString(),7})");

			Gui.Text(10, 100 + baseY, $"Frames S: {current.sceneFrame}, A: {current.actorFrame}");
		}
	}
}
