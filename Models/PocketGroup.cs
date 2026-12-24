using System;
using System.Collections.Generic;

namespace DesktopPocket.Models
{
    public class PocketGroup
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public bool HasRelativePos { get; set; }
        public double RelativeX { get; set; }
        public double RelativeY { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public bool IsLocked { get; set; }
        public bool AutoHide { get; set; }
        public string DockEdge { get; set; }
        public List<PocketItem> Items { get; set; }

        public PocketGroup()
        {
            Id = Guid.NewGuid().ToString("N");
            Width = 160;
            Height = 188;
            DockEdge = "Right";
            Items = new List<PocketItem>();
        }
    }
}
