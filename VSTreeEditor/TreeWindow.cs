using System;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.Shell;

namespace VSTreeEditor
{
    [Guid("f0f1c243-8f64-46c6-9327-a0fe4c2df8ed")]
    public class TreeWindow : ToolWindowPane
    {
        public TreeWindow() : base(null)
        {
            this.Caption = "Designer Tree Explorer";
            this.Content = new TreeWindowControl();
        }
    }
}
