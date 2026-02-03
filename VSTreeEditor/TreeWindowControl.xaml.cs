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

        private IDesignerHost _currentHost;

        public void RefreshTree()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            StatusLabel.Text = "Scanning...";
            Log("RefreshTree called.");

            // Unhook old host
            if (_currentHost != null)
            {
                var changeService = _currentHost.GetService(typeof(IComponentChangeService)) as IComponentChangeService;
                if (changeService != null)
                {
                    changeService.ComponentAdded -= OnComponentChanged;
                    changeService.ComponentRemoved -= OnComponentChanged;
                    changeService.ComponentChanged -= OnComponentChanged;
                }
            }

            ControlTreeView.ItemsSource = null;

            var dte = (EnvDTE80.DTE2)ServiceProvider.GlobalProvider.GetService(typeof(SDTE));
            if (dte == null) { StatusLabel.Text = "No DTE"; Log("DTE is null"); return; }

            _currentHost = FindHost(dte);

            if (_currentHost != null)
            {
                Log($"Found host: {_currentHost.GetType().FullName}");
                StatusLabel.Text = "";
                var changeService = _currentHost.GetService(typeof(IComponentChangeService)) as IComponentChangeService;
                if (changeService != null)
                {
                    changeService.ComponentAdded += OnComponentChanged;
                    changeService.ComponentRemoved += OnComponentChanged;
                    changeService.ComponentChanged += OnComponentChanged;
                }

                var root = _currentHost.RootComponent;
                Log($"Root component: {root?.GetType().FullName ?? "null"}");
                if (root != null)
                {
                    var treeRoot = CreateNode(root, _currentHost);
                    ControlTreeView.ItemsSource = new List<NodeViewModel> { treeRoot };
                }
            }
            else
            {
                StatusLabel.Text = "No Designer Active";
                Log("No designer host found.");
            }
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
    

        private void OnComponentChanged(object sender, EventArgs e)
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

            // 1. Check for Controls property (Standard for WinForms)
            var controlsProp = component.GetType().GetProperty("Controls");
            if (controlsProp != null)
            {
                var controls = controlsProp.GetValue(component) as IEnumerable;
                if (controls != null)
                {
                    foreach (var child in controls)
                    {
                        if (child != null)
                            node.Children.Add(CreateNode(child, host));
                    }
                }
            }
            // 2. Check for IContainer (Components like Timers, Tooltips)
            else if (component is System.ComponentModel.IComponent comp && comp.Site?.Container != null)
            {
                // Note: Getting all from container might include siblings, so we use with caution
                // Usually we just care about visual controls for a "Tree Structure"
            }

            return node;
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
        public ObservableCollection<NodeViewModel> Children { get; } = new ObservableCollection<NodeViewModel>();
    }
}
