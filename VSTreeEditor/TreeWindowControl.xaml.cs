using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using System.Collections;
using System.ComponentModel.Design;
using Microsoft.VisualStudio;
using System.Linq;
using System.Windows.Media;

namespace VSTreeEditor
{
    public partial class TreeWindowControl : UserControl
    {
        private EnvDTE.WindowEvents _windowEvents;

        public TreeWindowControl()
        {
            this.InitializeComponent();
            Microsoft.VisualStudio.Shell.ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                await Microsoft.VisualStudio.Shell.ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                var dte = (EnvDTE80.DTE2)ServiceProvider.GlobalProvider.GetService(typeof(SDTE));
                if (dte != null)
                {
                    _windowEvents = dte.Events.WindowEvents;
                    _windowEvents.WindowActivated += (got, lost) => RefreshTree();
                }
                RefreshTree();
            }).FileAndForget("VSTreeEditor.Init");
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            RefreshTree();
        }

        private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            ApplyFilter();
        }

        private List<NodeViewModel> _allRoots = new List<NodeViewModel>();

        private void ApplyFilter()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            string query = SearchBox.Text.ToLower();
            if (string.IsNullOrWhiteSpace(query))
            {
                ControlTreeView.ItemsSource = _allRoots;
                return;
            }

            var filtered = FilterNodes(_allRoots, query);
            ControlTreeView.ItemsSource = filtered;
            Log($"Filtered to {filtered.Count} root matches for '{query}'.");
        }

        private List<NodeViewModel> FilterNodes(IEnumerable<NodeViewModel> nodes, string query)
        {
            var results = new List<NodeViewModel>();
            foreach (var node in nodes)
            {
                var filteredChildren = FilterNodes(node.Children, query);
                bool matches = node.Name.ToLower().Contains(query) || node.TypeName.ToLower().Contains(query);

                if (matches || filteredChildren.Count > 0)
                {
                    var newNode = new NodeViewModel
                    {
                        Name = node.Name,
                        TypeName = node.TypeName,
                        Component = node.Component,
                        TypeColor = node.TypeColor,
                        IsExpanded = matches || filteredChildren.Count > 0
                    };
                    foreach (var c in filteredChildren) newNode.Children.Add(c);
                    results.Add(newNode);
                }
            }
            return results;
        }

        private IDesignerHost _currentHost;

        public void RefreshTree()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            StatusLabel.Text = "Scanning...";
            Log("RefreshTree called.");

            ControlTreeView.ItemsSource = null;
            _allRoots.Clear();

            var dte = (EnvDTE80.DTE2)ServiceProvider.GlobalProvider.GetService(typeof(SDTE));
            if (dte == null) { StatusLabel.Text = "No DTE"; return; }

            _currentHost = FindHost(dte);

            if (_currentHost != null)
            {
                try {
                    Log($"Building tree from: {_currentHost.GetType().FullName}");
                    
                    var componentMap = new Dictionary<string, NodeViewModel>();
                    var compList = new List<System.ComponentModel.IComponent>();

                    // 1. Gather and Map all components
                    foreach (System.ComponentModel.IComponent comp in _currentHost.Container.Components)
                    {
                        var node = CreateNodeBase(comp);
                        string id = GetUniqueId(comp);
                        componentMap[id] = node;
                        compList.Add(comp);
                    }

                    // 2. Reconstruct Tree via Parent pointers
                    var roots = new List<NodeViewModel>();
                    foreach (var comp in compList)
                    {
                        var node = componentMap[GetUniqueId(comp)];
                        var parent = GetParent(comp);
                        
                        if (parent != null)
                        {
                            string parentId = GetUniqueId(parent);
                            if (componentMap.TryGetValue(parentId, out var parentNode))
                            {
                                parentNode.Children.Add(node);
                                continue;
                            }
                        }
                        
                        roots.Add(node);
                    }

                    _allRoots = roots;
                    ApplyFilter();
                    StatusLabel.Text = $"Ready ({compList.Count} items)";
                }
                catch (Exception ex) {
                    Log($"Fatal error building tree: {ex.Message}");
                    StatusLabel.Text = "Scan Error";
                }
            }
            else
            {
                StatusLabel.Text = "No Designer Active";
            }
        }

        private string GetUniqueId(object component)
        {
            if (component == null) return string.Empty;
            
            // Try Id property (Specific to Proxy objects)
            try {
                var idProp = System.ComponentModel.TypeDescriptor.GetProperties(component).Find("Id", true);
                if (idProp != null) return idProp.GetValue(component)?.ToString() ?? string.Empty;
            } catch { }

            // Fallback to Name
            return GetName(component);
        }

        private object GetParent(object component)
        {
            try {
                return System.ComponentModel.TypeDescriptor.GetProperties(component).Find("Parent", true)?.GetValue(component);
            } catch { return null; }
        }

        private NodeViewModel CreateNodeBase(object component)
        {
            return new NodeViewModel
            {
                Name = GetName(component),
                TypeName = component.GetType().Name.Replace("Proxy", "").Split('`')[0],
                Component = component,
                TypeColor = GetTypeColor(component.GetType())
            };
        }

        private IDesignerHost FindHost(EnvDTE80.DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            
            // 1. Current Window
            if (dte.ActiveWindow != null)
            {
                Log($"Active window: {dte.ActiveWindow.Caption} ({dte.ActiveWindow.Type})");
                try { 
                    object obj = dte.ActiveWindow.Object;
                    Log($"Active window object: {obj?.GetType().FullName ?? "null"}");
                    if (obj is IDesignerHost h) return h; 
                } catch (Exception ex) { Log($"Err active window: {ex.Message}"); }
            }

            // 2. Active Document
            if (dte.ActiveDocument != null)
            {
                Log($"Active document: {dte.ActiveDocument.FullName}");
                try { 
                    object obj = dte.ActiveDocument.Object("Designer");
                    Log($"Active document designer object: {obj?.GetType().FullName ?? "null"}");
                    if (obj is IDesignerHost h) return h; 
                } catch (Exception ex) { Log($"Err active doc designer: {ex.Message}"); }
            }

            // 3. Search all open windows
            Log("Searching all windows...");
            try
            {
                foreach (EnvDTE.Window window in dte.Windows)
                {
                    Log($"Window: {window.Caption} Type: {window.Type}");
                    if (window.Object is IDesignerHost h) {
                        Log("Found host in window search.");
                        return h;
                    }
                }
            } catch (Exception ex) { Log($"Err window search: {ex.Message}"); }
            
            return null;
        }
    

        private void OnComponentChanged(object sender, System.ComponentModel.Design.ComponentEventArgs e)
        {
            Microsoft.VisualStudio.Shell.ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                await Microsoft.VisualStudio.Shell.ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                RefreshTree();
            }).FileAndForget("VSTreeEditor.Refresh");
        }
    

        private IVsOutputWindowPane _logPane;

        private void Log(string message)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (_logPane == null)
            {
                IVsOutputWindow outWindow = (IVsOutputWindow)ServiceProvider.GlobalProvider.GetService(typeof(SVsOutputWindow));
                if (outWindow == null) return;

                Guid customGuid = new Guid("4A999A9C-964B-4D3C-A7AD-7F97A3ADAC5D");
                outWindow.CreatePane(ref customGuid, "VSTreeEditor", 1, 1);
                outWindow.GetPane(ref customGuid, out _logPane);
            }
            _logPane?.OutputStringThreadSafe($"[{DateTime.Now.ToString("HH:mm:ss")}] {message}\n");
        }

        private NodeViewModel CreateNode(object component, IDesignerHost host)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var node = new NodeViewModel
            {
                Name = GetName(component),
                TypeName = component.GetType().Name,
                Component = component,
                TypeColor = GetTypeColor(component.GetType())
            };

            Log($"Traversing: {node.Name} ({node.TypeName})");

            try 
            {
                object childrenObj = null;
                string foundVia = null;

                // 1. Check Properties via TypeDescriptor (Best for Proxies)
                var props = System.ComponentModel.TypeDescriptor.GetProperties(component);
                string[] propNames = { "Controls", "Items", "Children", "Content" };
                
                foreach (var pName in propNames)
                {
                    var p = props.Find(pName, true);
                    if (p != null)
                    {
                        try {
                            childrenObj = p.GetValue(component);
                            if (childrenObj != null) { foundVia = pName; break; }
                        } catch (Exception ex) { Log($"  -> [Prop:{pName}] GetValue error: {ex.Message}"); }
                    }
                }

                if (childrenObj != null)
                {
                    Log($"  -> Potential children via '{foundVia}': {childrenObj.GetType().FullName}");
                    
                    // Try IEnumerable first
                    if (childrenObj is System.Collections.IEnumerable en)
                    {
                        int count = 0;
                        foreach (var child in en)
                        {
                            if (child != null)
                            {
                                node.Children.Add(CreateNode(child, host));
                                count++;
                            }
                        }
                        Log($"  -> Added {count} children via IEnumerable.");
                    }
                    else
                    {
                        Log($"  -> Not IEnumerable. Trying Reflection fallback...");
                        // Fallback: Count + Indexer
                        try {
                            var countProp = childrenObj.GetType().GetProperty("Count");
                            var indexer = childrenObj.GetType().GetProperties().FirstOrDefault(p => p.GetIndexParameters().Length == 1);
                            
                            if (countProp != null && indexer != null)
                            {
                                int count = (int)countProp.GetValue(childrenObj);
                                Log($"  -> Found Count={count}. Iterating via indexer...");
                                for (int i = 0; i < count; i++)
                                {
                                    var child = indexer.GetValue(childrenObj, new object[] { i });
                                    if (child != null) node.Children.Add(CreateNode(child, host));
                                }
                            }
                            else {
                                Log($"  -> No Count or Indexer found. Props: {string.Join(", ", childrenObj.GetType().GetProperties().Select(p => p.Name))}");
                            }
                        } catch (Exception ex) { Log($"  -> Indexer iter failed: {ex.Message}"); }
                    }
                }
                else
                {
                    var hasChildrenProp = props.Find("HasChildren", true);
                    if (hasChildrenProp != null) Log($"  -> HasChildren value: {hasChildrenProp.GetValue(component)}");
                }
            } catch (Exception ex) { Log($"  -> Error traversing {node.Name}: {ex.Message}"); }

            return node;
        }

        // Drag-and-Drop Support
        private Point _dragStartPoint;
        private NodeViewModel _draggedNode;

        private void TreeView_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _dragStartPoint = e.GetPosition(null);
        }

        private void TreeView_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
            {
                Point currentPosition = e.GetPosition(null);
                Vector diff = _dragStartPoint - currentPosition;

                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    var treeViewItem = FindAncestor<TreeViewItem>((DependencyObject)e.OriginalSource);
                    if (treeViewItem != null && treeViewItem.DataContext is NodeViewModel node)
                    {
                        _draggedNode = node;
                        DragDrop.DoDragDrop(treeViewItem, node, DragDropEffects.Move);
                    }
                }
            }
        }

        private void TreeView_DragOver(object sender, DragEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            
            if (e.Data.GetDataPresent(typeof(NodeViewModel)))
            {
                var targetItem = FindAncestor<TreeViewItem>((DependencyObject)e.OriginalSource);
                if (targetItem != null && targetItem.DataContext is NodeViewModel targetNode)
                {
                    // Check if target can accept children (is a container)
                    if (CanAcceptChildren(targetNode))
                    {
                        e.Effects = DragDropEffects.Move;
                        e.Handled = true;
                        return;
                    }
                }
            }
            
            e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        private void TreeView_Drop(object sender, DragEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            
            if (e.Data.GetDataPresent(typeof(NodeViewModel)))
            {
                var draggedNode = e.Data.GetData(typeof(NodeViewModel)) as NodeViewModel;
                var targetItem = FindAncestor<TreeViewItem>((DependencyObject)e.OriginalSource);
                
                if (targetItem != null && targetItem.DataContext is NodeViewModel targetNode && draggedNode != null)
                {
                    if (draggedNode == targetNode || IsDescendant(targetNode, draggedNode))
                    {
                        Log("Cannot drop a node onto itself or its descendants.");
                        return;
                    }

                    if (CanAcceptChildren(targetNode))
                    {
                        ReparentControl(draggedNode.Component, targetNode.Component);
                        e.Handled = true;
                    }
                }
            }
        }

        private bool CanAcceptChildren(NodeViewModel node)
        {
            // Check if the component type can have children
            var typeName = node.TypeName.ToLower();
            return typeName.Contains("panel") || 
                   typeName.Contains("group") || 
                   typeName.Contains("container") ||
                   typeName.Contains("form") ||
                   typeName.Contains("splitcontainer") ||
                   typeName.Contains("tabpage") ||
                   typeName.Contains("tabcontrol");
        }

        private bool IsDescendant(NodeViewModel potentialDescendant, NodeViewModel ancestor)
        {
            foreach (var child in ancestor.Children)
            {
                if (child == potentialDescendant || IsDescendant(potentialDescendant, child))
                    return true;
            }
            return false;
        }

        private void ReparentControl(object childComponent, object newParentComponent)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            
            try
            {
                Log($"Attempting to reparent {GetName(childComponent)} to {GetName(newParentComponent)}");

                // Get the Parent property via TypeDescriptor
                var childProps = System.ComponentModel.TypeDescriptor.GetProperties(childComponent);
                var parentProp = childProps.Find("Parent", true);
                
                if (parentProp != null && !parentProp.IsReadOnly)
                {
                    // Use designer transaction for undo support
                    using (var transaction = _currentHost?.CreateTransaction($"Move {GetName(childComponent)}"))
                    {
                        parentProp.SetValue(childComponent, newParentComponent);
                        transaction?.Commit();
                        Log($"Successfully reparented {GetName(childComponent)}");
                        RefreshTree();
                    }
                }
                else
                {
                    Log("Parent property is read-only or not found. Trying Controls collection...");
                    
                    // Fallback: manipulate Controls collections directly
                    var oldParent = GetParent(childComponent);
                    if (oldParent != null)
                    {
                        var oldParentProps = System.ComponentModel.TypeDescriptor.GetProperties(oldParent);
                        var oldControlsProp = oldParentProps.Find("Controls", true);
                        if (oldControlsProp != null)
                        {
                            var oldControls = oldControlsProp.GetValue(oldParent);
                            var removeMethod = oldControls?.GetType().GetMethod("Remove");
                            removeMethod?.Invoke(oldControls, new[] { childComponent });
                        }
                    }

                    var newParentProps = System.ComponentModel.TypeDescriptor.GetProperties(newParentComponent);
                    var newControlsProp = newParentProps.Find("Controls", true);
                    if (newControlsProp != null)
                    {
                        var newControls = newControlsProp.GetValue(newParentComponent);
                        var addMethod = newControls?.GetType().GetMethod("Add");
                        
                        using (var transaction = _currentHost?.CreateTransaction($"Move {GetName(childComponent)}"))
                        {
                            addMethod?.Invoke(newControls, new[] { childComponent });
                            transaction?.Commit();
                            Log($"Successfully reparented via Controls collection");
                            RefreshTree();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log($"Error reparenting control: {ex.Message}");
            }
        }

        private static T FindAncestor<T>(DependencyObject current) where T : DependencyObject
        {
            do
            {
                if (current is T ancestor)
                    return ancestor;
                current = VisualTreeHelper.GetParent(current);
            }
            while (current != null);
            return null;
        }
    

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            
            if (_allRoots == null || _allRoots.Count == 0)
            {
                Log("No tree to export.");
                return;
            }

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== Designer Control Hierarchy ===");
            sb.AppendLine();

            foreach (var root in _allRoots)
            {
                ExportNodeToString(root, sb, "", true);
            }

            string treeText = sb.ToString();
            
            // Copy to clipboard
            try
            {
                System.Windows.Clipboard.SetText(treeText);
                Log("Tree exported to clipboard!");
                StatusLabel.Text = "✓ Copied to clipboard";
            }
            catch (Exception ex)
            {
                Log($"Failed to copy to clipboard: {ex.Message}");
            }

            // Also log to output window
            Log("=== TREE EXPORT ===");
            Log(treeText);
        }

        private void ExportNodeToString(NodeViewModel node, System.Text.StringBuilder sb, string indent, bool isLast)
        {
            // Draw tree structure
            sb.Append(indent);
            if (indent.Length > 0)
            {
                sb.Append(isLast ? "└── " : "├── ");
            }
            
            sb.AppendLine($"{node.Name} : {node.TypeName}");

            // Process children
            string childIndent = indent + (isLast ? "    " : "│   ");
            for (int i = 0; i < node.Children.Count; i++)
            {
                bool isLastChild = (i == node.Children.Count - 1);
                ExportNodeToString(node.Children[i], sb, childIndent, isLastChild);
            }
        }

        private void MoveUpButton_Click(object sender, RoutedEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            MoveControl(-1);
        }

        private void MoveDownButton_Click(object sender, RoutedEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            MoveControl(1);
        }

        private void MoveControl(int direction)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (ControlTreeView.SelectedItem is NodeViewModel node && node.Component != null)
            {
                var component = node.Component;
                var parentProp = component.GetType().GetProperty("Parent");
                var parent = parentProp?.GetValue(component);

                if (parent != null)
                {
                    var controlsProp = parent.GetType().GetProperty("Controls");
                    var controls = controlsProp?.GetValue(parent);
                    if (controls != null)
                    {
                        var setIndexMethod = controls.GetType().GetMethod("SetChildIndex");
                        var getIndexMethod = controls.GetType().GetMethod("GetChildIndex");

                        if (setIndexMethod != null && getIndexMethod != null)
                        {
                            int currentIndex = (int)getIndexMethod.Invoke(controls, new[] { component });
                            int newIndex = currentIndex + direction;

                            using (var trans = _currentHost?.CreateTransaction("Move Control"))
                            {
                                setIndexMethod.Invoke(controls, new[] { component, newIndex });
                                trans?.Commit();
                            }
                            RefreshTree();
                        }
                    }
                }
            }
        }

        private void ControlTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (e.NewValue is NodeViewModel node && node.Component != null)
            {
                var selectionService = GetDesignerService<ISelectionService>();
                selectionService?.SetSelectedComponents(new[] { node.Component }, SelectionTypes.Primary);
            }
        }

        private T GetDesignerService<T>() where T : class
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return _currentHost?.GetService(typeof(T)) as T;
        }

        private System.Windows.Media.Brush GetTypeColor(Type type)
        {
            if (type.Name.Contains("Button")) return System.Windows.Media.Brushes.LightSkyBlue;
            if (type.Name.Contains("Label") || type.Name.Contains("Text")) return System.Windows.Media.Brushes.LightGreen;
            if (type.Name.Contains("Panel") || type.Name.Contains("Group")) return System.Windows.Media.Brushes.PeachPuff;
            if (type.Name.Contains("Grid")) return System.Windows.Media.Brushes.Lavender;
            return System.Windows.Media.Brushes.LightGray;
        }

        private string GetName(object component)
        {
            if (component is System.ComponentModel.IComponent comp && comp.Site != null)
            {
                return comp.Site.Name;
            }
            return component?.ToString() ?? "Unknown";
        }
    }

    public class NodeViewModel
    {
        public string Name { get; set; }
        public string TypeName { get; set; }
        public object Component { get; set; }
        public System.Windows.Media.Brush TypeColor { get; set; }
        public bool IsExpanded { get; set; } = false;
        public ObservableCollection<NodeViewModel> Children { get; } = new ObservableCollection<NodeViewModel>();
    }
}
