using System.Linq;
using RatLab.LocalPair;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string KitchenPin = "ratlab.oven.kitchen", StoragePin = "ratlab.oven.storage";

    // Only observe the real chef HUD. Never issue, move or refresh an alert for a picture.
    private static void AlertPicture(string stage, string first, Vector3 a, string second, Vector3 b)
    {
        Require(Playing() && Game.GetControlledPlayerController() == Chef && Chef.IsOwner, "local chef for " + stage);
        var panel = (RectTransform)Screen.transform;
        Rect Pin(string id, Vector3 point)
        {
            var marker = Screen.AlertMessageElements.SingleOrDefault(p => p && p.Id == id);
            Require(marker && marker.isActiveAndEnabled && marker.transform.parent == Screen.AlertMessageParent &&
                Vector3.Distance(marker.WorldPos, point) < .01f && marker.transform.localScale.x > .1f &&
                marker.GetComponentsInChildren<Graphic>().Any(g => g.isActiveAndEnabled && !g.canvasRenderer.cull &&
                    g.color.a > 0), "visible native alert at " + id);
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(panel, marker.transform);
            var rect = new Rect(bounds.min, bounds.size);
            Log($"pin={id} world={marker.WorldPos:F3} panel={rect:F1}");
            Require(rect.width > 0 && rect.height > 0 && panel.rect.Contains(rect.center), "on screen " + id);
            return rect;
        }

        var left = Pin(first, a);
        var right = Pin(second, b);
        int bytes = HudCapture.Save(_gallery, Role, stage);
        Log($"picture={stage} bytes={bytes} alerts={first},{second} overlap={left.Overlaps(right)}");
    }
}
