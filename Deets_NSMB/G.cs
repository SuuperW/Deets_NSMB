using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Remoting.Messaging;
using System.Text.Json.Nodes;

using BizHawk.Client.Common;

using LibNW;

namespace Deets_NSMB
{
	internal static class G
	{
		public static TypeLibrary Library;
		public static SymbolSet Symbols;
		public static IMemoryApi Memory = null!; // will be set by BizHawk's reflection-based DI

		/// <summary>
		/// Being in a level does not necessarily mean that all the usual things are currently loaded.
		/// </summary>
		public static bool InLevel = false;
		public static uint CurrentLevelForRecording = uint.MaxValue;
		public static uint StageAndAreaId = 0x0f00; // an invalid id for default
		public static Dictionary<uint, int> LevelStartFrames = new();

		public static int ActorFrame = -1;

		private static Dictionary<uint, Action<Instance, IViewport, Color?>> _actorDrawFunctions;
		private static Dictionary<uint, Func<Instance, List<string>>> _actorTextFunctions;
		private static Dictionary<uint, Func<Instance, Instance, List<string>>> _actorDistanceFunctions;

		private static EnumType _objectClassID;

		static G()
		{
			JsonNode config = JsonNode.Parse(File.ReadAllText("../ExternalTools/deets_nsmb_config.json"))?.AsObject() ?? throw new Exception();
			string nsmb_lib = (string?)config["nsmb_lib"] ?? throw new Exception();
			Library = new TypeLibrary(nsmb_lib);

			Symbols = new();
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

			_objectClassID = (EnumType)Library.GetType("ObjectClassID")!;

			_actorDrawFunctions = new();
			_actorDrawFunctions.Add(_objectClassID.ValuedNames["SnowBank"], DrawSnowBank);
			_actorDrawFunctions.Add(_objectClassID.ValuedNames["StoneBlockUpDown"], DrawStoneBlock);
			_actorDrawFunctions.Add(_objectClassID.ValuedNames["StoneBlockLeftRight1"], DrawStoneBlock);
			_actorDrawFunctions.Add(_objectClassID.ValuedNames["StoneBlockLeftRight2"], DrawStoneBlock);
			_actorDrawFunctions.Add(_objectClassID.ValuedNames["StoneBlockSpecial"], DrawStoneBlock);
			_actorDrawFunctions.Add(_objectClassID.ValuedNames["Rope"], DrawRope);

			_actorTextFunctions = new();
			_actorTextFunctions.Add(_objectClassID.ValuedNames["StoneBlockUpDown"], GetStoneBlockText);
			_actorTextFunctions.Add(_objectClassID.ValuedNames["StoneBlockLeftRight1"], GetStoneBlockText);
			_actorTextFunctions.Add(_objectClassID.ValuedNames["StoneBlockLeftRight2"], GetStoneBlockText);
			_actorTextFunctions.Add(_objectClassID.ValuedNames["StoneBlockSpecial"], GetStoneBlockText);
			_actorTextFunctions.Add(_objectClassID.ValuedNames["Rope"], GetRopeText);

			_actorDistanceFunctions = new();
			_actorDistanceFunctions.Add(_objectClassID.ValuedNames["Rope"], GetRopeDistanceText);
		}

		private static void LoadSymbols(string path)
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

				FieldType type = Library.GetType(parts[2]) ?? throw new Exception($"Unknown type {parts[2]}");
				Symbols.Add(parts[1], new Field() {
					name = parts[1],
					offset = address,
					type = type
				});
			}
		}


		public static Instance Get(string path)
		{
			ReadInfo ri = StructReader.Get(path, Memory, Symbols);
			if (ri.error != null)
				throw new Exception($"No symbol {path}; {ri.error}");
			return ri.GetInstance();
		}


		public static void DrawActor(Instance actor, IViewport viewport, Color? color = null)
		{
			// TODO: ActiveCollider::listTail

			uint objClassId = (uint)actor.Get("id")!;
			if (_actorDrawFunctions.TryGetValue(objClassId, out var function))
			{
				function(GetBaseSupertype(actor), viewport, color);
				return;
			}

			Instance actorCategory = actor.Get("actorCategory")!;
			if (((int)actorCategory & 0x80) != 0) // StageEntity ... or StageActor? Or is Player lying?
			{
				Collider collider = Collider.Read(actor.Cast(Library.GetType("StageActor")!));
				if (collider.width.ReinterpretInt() == 0) return;

				fx32 left = collider.x - collider.width;
				fx32 top = collider.y + collider.height;
				viewport.DrawRectangle(left, top, collider.width * 2, collider.height * 2, color ?? Color.Red);
			}
		}

		public static void DrawMario(MarioData mario, IViewport viewport, Color color)
		{
			fx32 left = mario.x - mario.width;
			fx32 top = mario.y + mario.height;

			viewport.DrawRectangle(left, top, mario.width * 2, mario.height, color);
		}

		private static void DrawSnowBank(Instance snowBank, IViewport viewport, Color? color)
		{
			fx32 baseX = (fx32)snowBank.Get("position.x")!;
			fx32 baseY = (fx32)snowBank.Get("position.y")!;
			
			Instance segment = snowBank.Get("segments.0")!;
			int segmentId = 0;
			while (true)
			{
				fx32 startX = (fx32)segment.Get("start.x")! + baseX;
				fx32 startY = (fx32)segment.Get("start.y")! + baseY;
				fx32 endX = (fx32)segment.Get("end.x")! + baseX;
				fx32 endY = (fx32)segment.Get("end.y")! + baseY;

				viewport.DrawLine(startX, startY, endX, endY, color ?? Color.Black);

				Instance nextPtr = segment.Get("next")!;
				if ((uint)nextPtr == 0) // need to update LibNW to support pointer -> uint cast
					break;
				segmentId++;
				segment = snowBank.Get($"segments.{segmentId}")!;
			}
		}

		private static void DrawStoneBlock(Instance stoneBlock, IViewport viewport, Color? color)
		{
			if (color == null) return; // only draw when highlighted

			Instance collider = stoneBlock.Get("collider")!;
			Instance corner1 = collider.Get("originPointAbs")!;
			Instance corner2 = collider.Get("endPointAbs")!;

			viewport.DrawBox((fx32)corner1.Get("x")!, (fx32)corner1.Get("y")!, (fx32)corner2.Get("x")!, (fx32)corner2.Get("y")!, color.Value);
		}

		private static void DrawRope(Instance rope, IViewport viewport, Color? color)
		{
			foreach (Rope.RopePointInfo p in Rope.GetPoints(rope))
			{
				viewport.DrawPoint(p.x, p.y, color ?? Color.Red);
			}
		}

		public static List<string> GetActorText(Instance actor)
		{
			uint objClassId = (uint)actor.Get("id")!;
			actor = GetBaseSupertype(actor);
			if (_actorTextFunctions.TryGetValue(objClassId, out var function))
			{
				return function(actor);
			}
			return GetGenericActorText(actor);
		}

		private static List<string> GetGenericActorText(Instance actor)
		{
			Instance position = actor.Get("position")!;
			Instance lastPosition = actor.Get("lastPosition")!;
			Instance velocity = actor.Get("velocity")!;

			fx32 x = (fx32)position.Get("x")!;
			fx32 y = (fx32)position.Get("y")!;
			fx32 lastX = (fx32)lastPosition.Get("x")!;
			fx32 lastY = (fx32)lastPosition.Get("y")!;
			fx32 velX = (fx32)velocity.Get("x")!;
			fx32 velY = (fx32)velocity.Get("y")!;

			List<string> output = new();
			output.Add($"X: {FullBarFormat(x)} ({(x - lastX).BarString(),7})");
			output.Add($"Y: {FullBarFormat(y)} ({(y - lastY).BarString(),7})");
			output.Add($"X Sp: {velX.BarString(),7}");
			output.Add($"Y Sp: {velY.BarString(),7}");

			Instance? state = actor.Get("updateFunction");
			if (state != null && state.Get("func") is Instance funcPtr)
			{
				uint addr = funcPtr.Get("0")!.address; // dereference
				List<string>? symbols = Symbols.Get(addr);
				if (symbols != null)
					output.Add($"State: {symbols[0]}");
				else
					output.Add($"State: {addr:X8}");
			}

			return output;
		}

		private static List<string> GetStoneBlockText(Instance stoneBlock)
		{
			Instance position = stoneBlock.Get("collider.originPointAbs")!;

			fx32 x = (fx32)position.Get("x")!;
			fx32 y = (fx32)position.Get("y")!;

			List<string> output = new();
			output.Add($"X: {FullBarFormat(x)}");
			output.Add($"Y: {FullBarFormat(y)}");
			// unless we start recording information to use on future frames, we have no reliable way to show real position delta

			return output;
		}

		private static List<string> GetRopeText(Instance rope)
		{
			List<string> lines = new();
			foreach (Rope.RopePointInfo p in Rope.GetPoints(rope))
			{
				lines.Add($"{FullBarFormat(p.x)}, {FullBarFormat(p.y)}");
			}
			return lines;
		}
		
		public static string? GetBaseSupertypeName(Instance obj)
		{
			uint objClassId = (uint)obj.Get("id")!;
			if (_objectClassID.NamedValues.TryGetValue(objClassId, out string objTypeName))
				return objTypeName;
			else
				return null;
		}

		public static Instance GetBaseSupertype(Instance obj)
		{
			if (obj.type.Name != "Base" && !obj.type.ListSubtypes().Any(t => t.Name == "Base")) throw new Exception("Object instacne is not type Base");

			string? objTypeName = GetBaseSupertypeName(obj);
			if (objTypeName != null)
			{
				FieldType? ft = Library.GetType(objTypeName);
				if (ft != null) return obj.Cast(ft);
			}

			int objType = (int)obj.Get("type")!;
			if (objType == 2) // actor
			{
				obj = obj.Cast(Library.GetType("Actor")!);
				// actorCategory is not a reliably indicator of type
				// is actorType?
				uint categorys = (uint)obj.Get("actorCategory")!;
				int actorType = (int)obj.Get("actorType")!;
				if (actorType == 2)
					return obj.Cast(Library.GetType("StageEntity")!);
				else
					return obj;
			}
			else if (objType == 1)
				return obj.Cast(Library.GetType("Scene")!);
			else if (objType == 0)
				return obj; // we have no class for this
			else
				throw new Exception("Invalid objType.");
		}


		public static List<string> GetActorDistanceText(Instance a, Instance b)
		{
			Instance actorCategory = a.Get("actorCategory")!;
			if (((int)actorCategory & 0x80) == 0) // StageEntity
				return new();
			actorCategory = b.Get("actorCategory")!;
			if (((int)actorCategory & 0x80) == 0) // StageEntity
				return new();

			a = GetBaseSupertype(a);
			b = GetBaseSupertype(b);

			uint objClassId = (uint)a.Get("id")!;
			if (_actorDistanceFunctions.TryGetValue(objClassId, out var function))
			{
				return function(a, b);
			}

			List<string> output = new();
			Collider colliderA = Collider.Read(a);
			if (colliderA.width.ReinterpretInt() == 0) return output;
			Collider colliderB = Collider.Read(b);
			if (colliderB.width.ReinterpretInt() == 0) return output;

			fx32 distanceRight = (colliderB.x - colliderB.width) - (colliderA.x + colliderA.width);
			fx32 distanceLeft = (colliderA.x - colliderA.width) - (colliderB.x + colliderB.width);
			fx32 distanceH = distanceRight > distanceLeft ? distanceRight : distanceLeft;
			output.Add($"X: {distanceH.BarString()}");

			fx32 distanceUp = (colliderB.y - colliderB.height) - (colliderA.y + colliderA.height);
			fx32 distanceDown = (colliderA.y - colliderA.height) - (colliderB.y + colliderB.height);
			fx32 distanceV = distanceUp > distanceDown ? distanceUp : distanceDown;
			output.Add($"Y: {distanceV.BarString()}");

			return output;
		}

		private static List<string> GetRopeDistanceText(Instance rope, Instance b)
		{
			List<string> output = new();
			
			List<Rope.RopePointInfo> points = Rope.GetPoints(rope).ToList();
			Instance bPosition = b.Get("position")!;
			Instance bOffset = b.Get("centerOffset")!;
			fx32 bX = (fx32)bPosition.Get("x")!;
			fx32 bBot = (fx32)bPosition.Get("y")!;
			fx32 bTop = bBot + (fx32)bOffset.Get("y")! * 2;

			fx32 four = new(0x4000);
			Predicate<Rope.RopePointInfo> inVerticalRange = p => (p.y - bBot).Abs() <= four || (p.y - bTop).Abs() <= four;
			int first = points.FindIndex(inVerticalRange);
			if (first == -1)
			{
				output.Add("No points in vertical range.");
				return output;
			}
			first = Math.Max(0, first - 1);
			int last = points.FindLastIndex(inVerticalRange);
			last = Math.Min(points.Count - 1, last + 1);

			for (int i = first; i <= last; i++)
			{
				char vr = inVerticalRange(points[i]) ? 'X' : '-';
				char bug = points[i].isBuggy ? '!' : ' ';
				output.Add($"{vr} {i}: {(points[i].x - bX).BarString()} {bug}");
			}

			return output;
		}

		public static string BasicWatchBarFormat(fx32 value, bool allowNegative = true)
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

		public static string FullBarFormat(fx32 value)
		{
			int raw = value.ReinterpretInt();
			bool negative = false;
			if (raw < 0)
			{
				negative = true;
				raw = -raw;
			}
			int pixels = (raw >> 12) & 0xf;
			int blocks = raw >> 16;
			int part = raw & 0xfff;
			return $"{(negative ? "-" : " ")}{blocks:D3}|{pixels:D2}|{part:D4}";
		}


		private static readonly uint[] singleInstanceKinds = [ 3, 303, 316 ]; // we should never have more than one of these at a time, and they should all share the same ID
		public static string GetObjectId(Instance obj)
		{
			obj = GetBaseSupertype(obj);
			if (obj.type.Name == "Player")
			{
				if (obj.address == (uint)Get("Game::players.0"))
					return "P1";
				else
					return "P2";
			}

			uint objClassId = (uint)obj.Get("id")!;
			if (singleInstanceKinds.Contains(objClassId))
			{
				return $"o{objClassId}";
			}

			Instance? spawnFlags = obj.Get("objectSpawnFlags");
			if (spawnFlags != null)
			{
				Instance? deref = spawnFlags.Get("0");
				if (deref != null) // could be null
				{
					uint addr = deref.address;
					uint baseAddr = Symbols.Get("Stage::objectSpawnFlags")!.offset;
					return $"s{addr - baseAddr}_{StageAndAreaId:x}";
				}
			}

			Instance guid = obj.Get("guid")!;
			return $"g{(uint)guid}_{objClassId}";
		}
	}
}
