using System.Collections;
using System.Linq;
using RatLab.Advanced;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckPhoneClue()
    {
        int saved = Restaurant.Layout;
        Restaurant.Apply(0);
        var phone = Object.FindAnyObjectByType<PhoneInteractable>();
        var paper = GameObject.Find("/postit (1)");
        if (!phone || !paper || !paper.TryGetComponent<MeshRenderer>(out var mesh) || !mesh.sharedMaterial ||
            !paper.transform.Find("Text (TMP)") ||
            !paper.transform.Find("Text (TMP)").TryGetComponent<TextMeshPro>(out var label))
        {
            Check("original phone and handwritten note present", false);
            Restaurant.Apply(saved);
            yield break;
        }
        var note = paper.transform;
        var home = new Pose(note.position, note.rotation);
        var title = label.transform.localPosition;
        var material = mesh.sharedMaterial;
        string wanted = phone.WantedNumber;
        bool Home() => Near(note.position, home.position) && Quaternion.Angle(note.rotation, home.rotation) < .1f;
        var plans = Enumerable.Range(1, Seating.Plans).Select(n => Seating.Compose(2, n)).ToArray();
        try
        {
            foreach (int site in new[] { 7, 9, 8, 10 })
            {
                int plan = plans.FirstOrDefault(p => Seating.Site(p, 2) == site);
                Restaurant.Apply(plan);
                if (plan == 0 || Restaurant.Layout != plan)
                {
                    Check($"phone layout at {site} applied", false);
                    yield break;
                }
                Exercises.FocusStation(2);
                yield return Delay(.4f);
                Check($"phone {site} keeps the original paper, localized title and target",
                    paper == GameObject.Find("/postit (1)") && mesh.sharedMaterial == material &&
                    material.name.StartsWith("postit_mom", System.StringComparison.Ordinal) &&
                    label.transform.parent == note && Near(label.transform.localPosition, title) &&
                    label.TryGetComponent<FontSetter>(out var font) && font.MyFontType == FontType.World &&
                    !string.IsNullOrEmpty(wanted) && phone.WantedNumber == wanted);
                if (site == 8)
                {
                    Check("hearth plan restores the original phone note", Home());
                    continue;
                }
                var eye = Exercises.Mice[0].FirstPersonCameraPosition.position;
                var local = Quaternion.Inverse(Restaurant.Rotation(site)) * (note.position - Restaurant.Place(site));
                Check($"phone {site} note faces the caller above the handset",
                    !Home() && Mathf.Abs(local.x) < .15f && local.y is > .27f and < .50f &&
                    local.z is > -.61f and < -.25f && Vector3.Dot(note.forward, (eye - note.position).normalized) > .6f &&
                    note.up.y < -.95f && note.GetComponentsInChildren<MeshRenderer>().All(r => r.enabled && !r.forceRenderingOff));
                // 数字在纸面下半部，逐位从鼠眼查向纸张的视线，避开听筒和柜旁的装饰。
                bool Clear(int index)
                {
                    var digit = note.position + note.up * .055f + note.right * ((index - 4.5f) * .018f) + note.forward * .006f;
                    var ray = digit - eye;
                    return !Physics.RaycastAll(eye, ray.normalized, ray.magnitude, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore).Any(hit => !hit.collider.GetComponentInParent<RatController>());
                }
                Check($"phone {site} all digits unobstructed from the tour", Enumerable.Range(0, 10).All(Clear));
                Snapshot($"phone-note-{site}");
                var placed = new Pose(note.position, note.rotation);
                Restaurant.Apply(plan);
                Check($"phone {site} repeated layout leaves the note in place", Near(note.position, placed.position) &&
                    Quaternion.Angle(note.rotation, placed.rotation) < .1f);
            }
            Restaurant.Apply(0);
            Check("disabling shuffled tasks restores the exact original note", Home() && mesh.sharedMaterial == material);
        }
        finally
        {
            Restaurant.Apply(saved);
        }
    }
}
