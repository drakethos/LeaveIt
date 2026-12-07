using UnityEngine;

namespace LeaveIt.UI
{
    /// <summary>
    /// Quick menu: recent drops, category toggles, presets.
    /// Built with Unity UI in code (no ModLib). STUB: no widgets yet.
    /// </summary>
    public class LeaveItMenu : MonoBehaviour
    {
        public bool IsOpen { get; private set; }

        public void Toggle()
        {
            IsOpen = !IsOpen;
            // TODO: show or hide the root canvas, rebuild lists from FilterService.
        }

        // TODO sections:
        //  - Presets (Categories.Presets)
        //  - Categories (Categories.Defaults), on/off per category
        //  - Recent drops (FilterService.Recent), tap to block until grabbed
    }
}
