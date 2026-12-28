using System.Linq;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static void CheckScarecrowModel(ChefController chef)
    {
        var anchor = FieldEffects.ChefDouble;
        if (!anchor)
        {
            Check("robot double has a visual root", false);
            return;
        }
        var parts = anchor.GetComponentsInChildren<SkinnedMeshRenderer>();
        var source = chef.Visuals.GetComponentsInChildren<SkinnedMeshRenderer>().Where(p => p.enabled).ToArray();
        Check("double copies only active chef meshes, with independent bones", parts.Length == source.Length &&
            parts.All(p => p.enabled && p.sharedMesh && p.rootBone && p.rootBone.IsChildOf(anchor) &&
                p.bones.All(b => !b || b.IsChildOf(anchor))) &&
            source.All(s => parts.Count(p => p.sharedMesh == s.sharedMesh) == source.Count(p => p.sharedMesh == s.sharedMesh)));
        Check("double contains only renderers, transforms and its effect", anchor.GetComponentsInChildren<Component>(true)
            .All(c => c is Transform or SkinnedMeshRenderer or FieldEffects));

        var skins = chef.Visuals.GetComponentsInChildren<UpdateMaterialBasedOnChefSkin>();
        var eyes = chef.Visuals.GetComponentInChildren<ChefEyeUpdater>();
        Check("robot skin includes each hand and leaves the real chef unchanged", chef.Skin == ChefSkin.Default &&
            skins.Any(s => s.transform.IsChildOf(chef.LeftChefHand.transform)) &&
            skins.Any(s => s.transform.IsChildOf(chef.RightChefHand.transform)) &&
            skins.All(s => s.RobotMaterial && s.GetComponent<SkinnedMeshRenderer>() is { } body &&
                body.sharedMaterial == s.NormalMaterial &&
                parts.Count(p => p.sharedMesh == body.sharedMesh && p.sharedMaterial == s.RobotMaterial) ==
                source.Count(p => p.sharedMesh == body.sharedMesh)));
        Check("robot eyes are on the dummy alone", eyes && eyes.RobotEyeNormal &&
            eyes.Renderer is SkinnedMeshRenderer face && face.sharedMaterial == eyes.NormalEyes &&
            parts.Any(p => p.sharedMesh == face.sharedMesh && p.sharedMaterial == eyes.RobotEyeNormal));
    }

    private static void CheckAlertEyes(ChefController chef)
    {
        var anchor = FieldEffects.ChefDouble;
        var eyes = chef.Visuals.GetComponentInChildren<ChefEyeUpdater>();
        var parts = anchor ? anchor.GetComponentsInChildren<SkinnedMeshRenderer>() : null;
        Check("robot alarm uses the native red eye material", eyes && eyes.RobotEyeChasing &&
            eyes.RobotEyeChasing == eyes.RobotEyeSearching && eyes.RobotEyeChasing != eyes.RobotEyeNormal &&
            eyes.RobotEyeChasing != eyes.NormalEyes && eyes.RobotEyeChasing != eyes.RobotEyeOff);
        Check("only the alerted dummy's eyes turn red", parts != null && eyes &&
            eyes.Renderer is SkinnedMeshRenderer face && face.sharedMaterial == eyes.NormalEyes &&
            parts.Count(p => p.sharedMaterial == eyes.RobotEyeChasing) == 1 &&
            parts.Any(p => p.sharedMesh == face.sharedMesh && p.sharedMaterial == eyes.RobotEyeChasing));
    }
}
