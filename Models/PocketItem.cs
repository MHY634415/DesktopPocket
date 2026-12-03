using System;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace DesktopPocket.Models
{
    public class PocketItem
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string OriginalPath { get; set; }
        public string StoredPath { get; set; }
        public string ItemType { get; set; }
        public bool IsManaged { get; set; }

        [ScriptIgnore]
        public ImageSource Icon { get; set; }

        [ScriptIgnore]
        public string EffectivePath
        {
            get
            {
                if (!string.IsNullOrEmpty(StoredPath))
                {
                    return StoredPath;
                }
                return OriginalPath;
            }
        }

        public PocketItem()
        {
            Id = Guid.NewGuid().ToString("N");
        }
    }
}
