using System.Collections;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static void CheckSentryTravel(Vector3 origin, ChefController chef)
    {
        var robot = FieldEffects.DecoyFor(chef.NetworkObjectId);
        Check("robot walks independently without a player, collision or interaction body", robot &&
            LayoutDrills.Flat(robot.position - origin).magnitude > .1f &&
            Vector3.Distance(robot.position, chef.CharacterController.transform.position) > .5f &&
            !robot.GetComponentInChildren<PlayerController>(true) && !robot.GetComponentInChildren<Collider>(true) &&
            !robot.GetComponentInChildren<Interactable>(true) && GameManager.instance.ChefControllers.Count == 1);
    }

    private static IEnumerator CheckSentryWalk(Transform robot, ChefController chef)
    {
        // 相对根节点取样，避免把整个人偶平移误认为在走路。
        var animator = robot.GetComponentInChildren<Animator>();
        var bones = robot.GetComponentsInChildren<Transform>();
        var feet = bones.Where(t => t.name == chef.LeftFootTransform.name || t.name == chef.RightFootTransform.name).ToArray();
        var hands = bones.Where(t => t.parent && ((t.parent.name == chef.LeftChefHand.AttachedTo.name &&
            t.name == chef.LeftChefHand.name) || (t.parent.name == chef.RightChefHand.AttachedTo.name &&
            t.name == chef.RightChefHand.name))).ToArray();
        Vector3 Relative(Transform bone) => robot.InverseTransformPoint(bone.position);
        var steps = feet.Select(Relative).ToArray();
        var swings = hands.Select(Relative).ToArray();
        yield return Delay(.27f);
        if (!robot || !animator)
        {
            Check("patrol keeps its independent animator", false);
            yield break;
        }
        float step = feet.Select((t, i) => Vector3.Distance(Relative(t), steps[i])).DefaultIfEmpty().Max();
        float swing = hands.Select((t, i) => Vector3.Distance(Relative(t), swings[i])).DefaultIfEmpty().Max();
        Room.Trace($"Sentry gait feet={feet.Length} step={step:F4} hands={hands.Length} swing={swing:F4}");
        Check("patrol drives the copied legs and hands independently of the stationary chef",
            animator.GetFloat("Speed") > 0 && animator.GetFloat("ForwardSpeed") > 0 &&
            feet.Length >= 2 && step > .005f && hands.Length == 2 && swing > .005f);
    }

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
        var animators = anchor.GetComponentsInChildren<Animator>(true);
        Check("double has one independent visual animator without events or root motion", animators.Length == 1 &&
            animators[0] != chef.Animator && !animators[0].fireEvents && !animators[0].applyRootMotion &&
            animators[0].runtimeAnimatorController == chef.Animator.runtimeAnimatorController);
        Check("double contains only renderers, transforms, its visual animator and its effect",
            anchor.GetComponentsInChildren<Component>(true).All(c => c is Transform or SkinnedMeshRenderer or Animator or FieldEffects));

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
