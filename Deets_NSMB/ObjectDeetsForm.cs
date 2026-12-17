using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

using BizHawk.Client.Common;
using BizHawk.Client.EmuHawk;

using LibNW;

namespace Deets_NSMB
{
	internal class ObjectDeetsForm : Form
	{
		private Instance? _obj;
		private IMemoryApi _memory;

		private Tree _deetsTree;
		private TreeNode _rootNode;
		private ContextMenuStrip _treeContextMenu;

		private Tree _userDeetsTree;
		private PathTextBox _typeHereBox;
		private TreeNode _typeHereNode;

		public string objectId;
		public int objectType;

		private class NodeInfo
		{
			public required Instance obj;
			public required string fieldName;
			public bool populated = false;
		}

		public ObjectDeetsForm(Instance obj, ITypeLibrary typeLibrary, IMemoryApi memoryApi)
		{
			if (obj.type.Name == "Base")
				obj = G.GetBaseSupertype(obj);

			_obj = obj;
			_memory = memoryApi;
			objectId = G.GetObjectId(obj);
			objectType = (int)obj.Get("id")!;

			this.ClientSize = new(280, 300);
			Text = $"{objectId}: {obj.type.Name} at {obj.address:X}";

			SplitContainer split = new()
			{
				Location = new(0, 0),
				Size = this.ClientSize,
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
				Orientation = Orientation.Horizontal,
				SplitterDistance = 100,
			};
			this.Controls.Add(split);

			_treeContextMenu = null!;
			MakeContextMenu();

			_deetsTree = null!;
			_rootNode = null!;
			MakeDeetsTree(split.Panel2);

			_userDeetsTree = null!;
			_typeHereBox = null!;
			_typeHereNode = null!;
			MakeUserDeetsTree(split.Panel1);
		}

		private void MakeContextMenu()
		{
			_treeContextMenu = new();
			ToolStripMenuItem item = new("Address: ?");
			_treeContextMenu.Items.Add(item);
			item.Click += (s, e) =>
			{
				TreeNode? node = (_treeContextMenu.SourceControl as Tree)?.SelectedNode;
				if (node == null || node.Tag == null) return;
				uint addr = ((NodeInfo)node.Tag).obj.address;
				if (addr != 0) Clipboard.SetText(addr.ToString("X"));
			};
			_treeContextMenu.Opened += (s, e) =>
			{
				TreeNode? node = (_treeContextMenu.SourceControl as Tree)?.SelectedNode;
				if (node == null || node.Tag == null)
				{
					item.Text = "NO ADDRESS";
					return;
				}

				uint addr = ((NodeInfo)node.Tag).obj.address;
				if (addr != 0) item.Text = $"Address: {addr:X}";
				else item.Text = "NO ADDRESS";
			};
		}

		private void MakeUserDeetsTree(Control parent)
		{
			_userDeetsTree = new()
			{
				Left = 3,
				Top = 3,
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
			};
			parent.Controls.Add(_userDeetsTree);

			_userDeetsTree.Width = parent.ClientSize.Width - _userDeetsTree.Margin.Right - _userDeetsTree.Left;
			_userDeetsTree.Height = parent.ClientSize.Height - _userDeetsTree.Margin.Bottom - _userDeetsTree.Top;

			_userDeetsTree.NodeExpandedChanged += DeetsTree_NodeExpandedStateChanged;

			_typeHereNode = _userDeetsTree.AddNode("[type here]");

			_typeHereBox = new(_obj!.type)
			{
				Width = _userDeetsTree.Width - 30,
				Visible = false,
				Enabled = false,
			};
			_userDeetsTree.Controls.Add(_typeHereBox);

			_userDeetsTree.Click += _userDeetsTree_Click;
			_typeHereBox.KeyDown += _typeHereBox_KeyDown;
			_typeHereBox.OnCommit += _typeHereBox_OnCommit;

			_userDeetsTree.ContextMenuStrip = _treeContextMenu;
		}

		private void MakeDeetsTree(Control parent)
		{
			_deetsTree = new()
			{
				Left = 3,
				Top = 3,
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
			};
			parent.Controls.Add(_deetsTree);

			_deetsTree.Width = parent.ClientSize.Width - _deetsTree.Margin.Right - _deetsTree.Left;
			_deetsTree.Height = parent.ClientSize.Height - _deetsTree.Margin.Bottom - _deetsTree.Top;

			NodeInfo ni = new() { obj = _obj!, fieldName = "root" };
			_rootNode = _deetsTree.AddNode("");
			_rootNode.Tag = ni;
			if (NodeNeedsChildren(_obj!)) _rootNode.Children.Add("placeholder");
			UpdateNode(_rootNode);

			_deetsTree.NodeExpandedChanged += DeetsTree_NodeExpandedStateChanged;

			_deetsTree.ContextMenuStrip = _treeContextMenu;
		}

		public void UpdateInstance(Instance? obj)
		{
			// This is only meant to handle null + address change. A given obj should have the same guid and type
			if (obj == null)
			{
				Text = $"{objectId}: despawned";
				_deetsTree.Visible = false;
				_obj = null;
				return;
			}
			if (_obj != null && obj.address == _obj.address) return; // nothing to do

			obj = G.GetBaseSupertype(obj);
			_obj = obj;

			Text = $"{objectId}: {obj.type.Name} at {obj.address:X}";
			NodeInfo ni = (NodeInfo)_rootNode.Tag!;
			ni.obj = obj;
			_deetsTree.Visible = true;

			_deetsTree.BeginChange();
			UpdateNode(_rootNode);
			if (_rootNode.Expanded)
				PopulateNode(_rootNode);
			_deetsTree.EndChange();
		}

		public void UpdateDeets()
		{
			if (_obj == null) return;

			_deetsTree.BeginChange();
			UpdateDeets(_rootNode);
			_deetsTree.EndChange();

			_userDeetsTree.BeginChange();
			foreach (TreeNode node in _userDeetsTree.RootNodes)
			{
				if (node.Tag is NodeInfo)
					UpdateDeets(node);
			}
			_userDeetsTree.EndChange();
		}

		private void DeetsTree_NodeExpandedStateChanged(Tree sender, Tree.NodeEventArgs e)
		{
			if (!e.Node.Expanded) return;
			TreeNode node = e.Node;
			if (node.Tag is null) return;
			NodeInfo ni = (NodeInfo)node.Tag;
			if (ni.populated == true) return;

			_deetsTree.BeginChange();
			bool select = _deetsTree.SelectedNode?.Text == "placeholder";
			node.Children.Clear();
			PopulateNode(node);
			if (select) _deetsTree.SelectNode(node.Children[0], true);
			_deetsTree.EndChange();
		}

		private void _typeHereBox_OnCommit(PathTextBox obj)
		{
			if (_obj == null)
			{
				HideTypeHereBox();
				return;
			}

			string path = _typeHereBox.Text.Trim();
			Instance? inst = _obj.Get(path);
			if (inst != null)
			{
				NodeInfo ni = new()
				{
					obj = inst,
					fieldName = path,
				};
				TreeNode node = _userDeetsTree.InsertNode(_typeHereBox.Text, _typeHereNode);
				node.Tag = ni;
				if (NodeNeedsChildren(inst)) node.Children.Add("placeholder");
				UpdateNode(node);
				HideTypeHereBox();
			}
			else
			{
				MessageBox.Show("Invalid path.");
			}
		}

		private void _typeHereBox_KeyDown(object sender, KeyEventArgs e)
		{
			if (_obj == null)
			{
				HideTypeHereBox();
				return;
			}

			if (e.KeyCode == Keys.Escape)
			{
				HideTypeHereBox();
			}
		}

		private void _userDeetsTree_Click(object sender, EventArgs e)
		{
			TreeNode? clickedNode = _userDeetsTree.CurrentMouseNode;
			if (clickedNode != _typeHereNode)
			{
				HideTypeHereBox();
				return;
			}

			Point? nodeLocation = _userDeetsTree.LocationOfNodeAt(-1);
			if (nodeLocation == null) // probably never, since we check node earleir
			{
				HideTypeHereBox();
				return;
			}

			ShowTypeHereBox(nodeLocation.Value);
		}

		private void HideTypeHereBox()
		{
			_typeHereBox.Visible = _typeHereBox.Enabled = false;
		}
		private void ShowTypeHereBox(Point nodeLocation)
		{
			_typeHereBox.Width = _userDeetsTree.Width - 30;
			_typeHereBox.Text = "";
			_typeHereBox.Visible = _typeHereBox.Enabled = true;
			_typeHereBox.Location = nodeLocation;
			_typeHereBox.Focus();
		}

		private void UpdateDeets(TreeNode node)
		{
			UpdateNode(node);
			if (node.Expanded)
			{
				foreach (TreeNode node2 in node.Children)
					UpdateDeets(node2);
			}
			else if (((NodeInfo)node.Tag!).populated)
			{
				UnpopulateNode(node);
			}
		}

		private bool NodeNeedsChildren(Instance obj)
		{
			if (obj.type is Pointer pt)
				return pt.Pointee != Primitive_Void.Instance && pt.Pointee != Primitive_Function.Instance;
			if (obj.type is ArrayType || obj.type.Fields.Count > 0)
				return true;
			return false;
		}

		private void UnpopulateNode(TreeNode node)
		{
			node.Children.Clear();
			NodeInfo ni = (NodeInfo)node.Tag!;
			ni.populated = false;
			if (NodeNeedsChildren(ni.obj)) node.Children.Add("placeholder");
		}

		private void UpdateNode(TreeNode node)
		{
			NodeInfo ni = (NodeInfo)node.Tag!;
			string text;
			if (ni.obj.type is Pointer pt)
			{
				uint addr = pt.ReadPointedAddress(_memory, ni.obj.address);
				List<string>? symbols = G.Symbols.Get(addr);
				if (symbols == null)
					text = $"{ni.fieldName}: pointer to {pt.Pointee.Name} at {addr:X8}";
				else
					text = $"{ni.fieldName}: pointer to {string.Join(", ", symbols)}";
				// if expanded and the address changed, re-populate
				if (node.Expanded && node.Children.Count != 0)
				{
					uint oldAddress = ((NodeInfo)node.Children[0].Tag!).obj.address;
					if (oldAddress != pt.ReadPointedAddress(_memory, ni.obj.address))
					{
						PopulateNode(node);
					}
				}
			}
			else if (ni.obj.type is Primitive_Void)
				text = $"{ni.fieldName}: void";
			else
				text = $"{ni.fieldName}: {ni.obj.type.Read(_memory, ni.obj.address)}";
			node.Text = text;
		}

		private void PopulateNode(TreeNode parentNode)
		{
			NodeInfo parentInfo = (NodeInfo)parentNode.Tag!;
			Instance obj = parentInfo.obj;
			bool repopulating = parentInfo.populated;
			int index = 0;
			parentInfo.populated = true;

			if (obj.type is Pointer pt)
			{
				// dereference
				uint addr = obj.address;
				uint pointee = pt.ReadPointedAddress(_memory, addr);
				obj = new Instance(pt.Pointee, pointee, _memory);
			}

			void MakeNode(NodeInfo ni)
			{
				if (!repopulating)
				{
					TreeNode node = parentNode.Children.Add("");
					node.Tag = ni;
					UpdateNode(node);
					if (NodeNeedsChildren(ni.obj)) node.Children.Add("placeholder");
				}
				else
				{
					TreeNode node = parentNode.Children[index];
					index++;
					ni.populated = ((NodeInfo)node.Tag!).populated;
					node.Tag = ni;
					UpdateNode(node);
					if (node.Expanded) PopulateNode(node);
				}
			}

			if (obj.type is ArrayType at)
			{
				for (int i = 0; i < at.ArrayLength; i++)
				{
					uint addr = obj.address + (uint)(i * at.BaseType.Size);
					NodeInfo ni = new() { obj = new Instance(at.BaseType, addr, _memory), fieldName = i.ToString() };
					MakeNode(ni);
				}
			}
			else if (obj.type is Pointer pt2)
			{
				// we had a pointer-to-pointer; already dereferenced once
				NodeInfo ni = new() { obj = new Instance(pt2, obj.address, _memory), fieldName = "0" };
				MakeNode(ni);
			}
			else
			{
				foreach (var kvp in obj.type.Fields)
				{
					FieldType ft = kvp.Value.type;
					if (ft is not Primitive_Void)
					{
						uint addr = obj.address + kvp.Value.offset;
						NodeInfo ni = new() { obj = new Instance(ft, addr, _memory), fieldName = kvp.Key };
						MakeNode(ni);
					}
					else
					{
						// this should be unreachable, right?
						throw new InvalidOperationException("Cannot create a void node.");
						//TreeNode node = parentNode.Children.Add("");
						//node.Tag = new NodeInfo() { obj = new Instance(Primitive_Void.Instance, 0, _memory), fieldName = kvp.Key };
						//UpdateNode(node);
					}
				}
			}
		}
	}
}
