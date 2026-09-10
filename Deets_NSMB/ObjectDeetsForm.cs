using System;
using System.Collections.Generic;
using System.Windows.Forms;

using BizHawk.Client.Common;
using BizHawk.Client.EmuHawk;

using LibNW;

namespace Deets_NSMB
{
	internal class ObjectDeetsForm : Form
	{
		private Instance _obj;
		private IMemoryApi _memory;

		private Tree _deetsTree;
		private TreeNode rootNode;
		private ContextMenuStrip treeContextMenu;

		private class NodeInfo
		{
			public required Instance obj;
			public required string fieldName;
			public bool populated = false;
		}

		public ObjectDeetsForm(Instance obj, ITypeLibrary typeLibrary, IMemoryApi memoryApi)
		{
			if (obj.type.Name == "Base")
			{
				int objClassId = (int)obj.Get("id")!;
				if (Enum.IsDefined(typeof(ObjectClassID), objClassId))
				{
					string objTypeName = Enum.GetName(typeof(ObjectClassID), objClassId);
					FieldType? ft = typeLibrary.GetType(objTypeName);
					if (ft != null)
					{
						obj = obj.Cast(ft);
					}
					else
					{
						// check and cast to actor?
					}
				}
			}

			_obj = obj;
			_memory = memoryApi;

			_deetsTree = new()
			{
				Left = 3,
				Top = 3,
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
			};
			Controls.Add(_deetsTree);

			this.ClientSize = new(240, 300);
			_deetsTree.Width = this.ClientSize.Width - _deetsTree.Margin.Right - _deetsTree.Left;
			_deetsTree.Height = this.ClientSize.Height - _deetsTree.Margin.Bottom - _deetsTree.Top;

			Text = $"{obj.type.Name} at {obj.address:X}";
			
			NodeInfo ni = new() { obj = _obj, fieldName = "root" };
			rootNode = _deetsTree.AddNode("");
			rootNode.Tag = ni;
			if (NodeNeedsChildren(_obj)) rootNode.Children.Add("placeholder");
			UpdateNode(rootNode);

			_deetsTree.NodeExpandedChanged += DeetsTree_NodeExpandedStateChanged;

			treeContextMenu = new();
			ToolStripMenuItem item = new("Address: ?");
			treeContextMenu.Items.Add(item);
			item.Click += (s, e) =>
			{
				TreeNode? node = _deetsTree.SelectedNode;
				if (node == null || node.Tag == null) return;
				uint addr = ((NodeInfo)node.Tag).obj.address;
				if (addr != 0) Clipboard.SetText(addr.ToString("X"));
			};
			treeContextMenu.Opened += (s, e) =>
			{
				TreeNode? node = _deetsTree.SelectedNode;
				if (node == null || node.Tag == null) return;
				uint addr = ((NodeInfo)node.Tag).obj.address;
				if (addr != 0) item.Text = $"Address: {addr:X}";
				else item.Text = "NO ADDRESS";
			};

			_deetsTree.ContextMenuStrip = treeContextMenu;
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

		public void UpdateDeets()
		{
			_deetsTree.BeginChange();
			UpdateDeets(rootNode);
			_deetsTree.EndChange();
		}

		private bool NodeNeedsChildren(Instance obj)
		{
			if (obj.type is Pointer pt)
				return pt.Pointee != Primitive_Void.Instance;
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
				text = $"{ni.fieldName}: pointer to {pt.Pointee.Name} at {ni.obj.type.Read(_memory, ni.obj.address)}";
			else if (ni.obj.type is Primitive_Void)
				text = $"{ni.fieldName}: void";
			else
				text = $"{ni.fieldName}: {ni.obj.type.Read(_memory, ni.obj.address)}";
			if (node.Text != text) // setting Text is very slow
				node.Text = text;
		}

		private void PopulateNode(TreeNode parentNode)
		{
			NodeInfo parentInfo = (NodeInfo)parentNode.Tag!;
			Instance obj = parentInfo.obj;
			parentInfo.populated = true;

			if (obj.type is Pointer pt)
			{
				// dereference
				uint addr = obj.address;
				uint pointee = pt.ReadPointedAddress(_memory, addr);
				obj = new Instance(pt.Pointee, pointee, _memory);
			}

			if (obj.type is ArrayType at)
			{
				for (int i = 0; i < at.ArrayLength; i++)
				{
					uint addr = obj.address + (uint)(i * at.BaseType.Size);
					NodeInfo ni = new() { obj = new Instance(at.BaseType, addr, _memory), fieldName = i.ToString() };
					TreeNode node = parentNode.Children.Add("");
					node.Tag = ni;
					UpdateNode(node);
					if (NodeNeedsChildren(ni.obj)) node.Children.Add("placeholder");
				}
			}
			else if (obj.type is Pointer pt2)
			{
				// we had a pointer-to-pointer; already dereferenced once
				NodeInfo ni = new() { obj = new Instance(pt2, obj.address, _memory), fieldName = "0" };
				TreeNode node = parentNode.Children.Add("");
				node.Tag = ni;
				UpdateNode(node);
				if (NodeNeedsChildren(ni.obj)) node.Children.Add("placeholder");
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
						TreeNode node = parentNode.Children.Add("");
						node.Tag = ni;
						UpdateNode(node);
						if (NodeNeedsChildren(ni.obj)) node.Children.Add("placeholder");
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
