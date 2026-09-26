using System;
using System.Drawing;
using System.IO;
using System.Text.Json.Nodes;

using BizHawk.Client.Common;

using LibNW;

namespace Deets_NSMB
{
	internal static class G
	{
		public static TypeLibrary Library;
		public static SymbolSet Symbols;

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



		public static bool DrawActor(Instance actor, CamData camData, IGuiApi gui, Color color)
		{
			if (camData.frame == -1) return false;

			Instance actorCategory = actor.Get("actorCategory")!;
			if (((int)actorCategory & 0x80) != 0) // StageEntity
			{
				Collider collider = Collider.Read(actor.Cast(Library.GetType("StageEntity")!));
				if (collider.width.ReinterpretInt() == 0) return false;
				// draw it
				fx32 left = collider.x - collider.width;
				fx32 top = collider.y + collider.height;
				Rectangle rect = camData.TransformToEmuSurface(left, top, collider.width, collider.height);
				gui.DrawRectangle(rect.X, rect.Y, rect.Width, rect.Height,
					line: color,
					surfaceID: DisplaySurfaceID.EmuCore);

				return true;
			}

			return false;
		}

		public static bool DrawMario(MarioData mario, CamData camData, IGuiApi gui, Color color)
		{
			if (camData.frame == -1) return false;

			fx32 left = mario.x - mario.width;
			fx32 top = mario.y + mario.height;
			Rectangle rect = camData.TransformToEmuSurface(left, top, mario.width * 2, mario.height);
			gui.DrawRectangle(rect.X, rect.Y, rect.Width, rect.Height,
				line: color,
				surfaceID: DisplaySurfaceID.EmuCore);

			return true;
		}

		public static Instance GetBaseSupertype(Instance obj)
		{
			if (obj.type.Name == "Base")
			{
				int objClassId = (int)obj.Get("id")!;
				if (Enum.IsDefined(typeof(ObjectClassID), objClassId))
				{
					string objTypeName = Enum.GetName(typeof(ObjectClassID), objClassId);
					FieldType? ft = Library.GetType(objTypeName);
					if (ft != null)
					{
						return obj.Cast(ft);
					}
					else
					{
						// check and cast to actor?
					}
				}
			}

			return obj;
		}
	}
}
