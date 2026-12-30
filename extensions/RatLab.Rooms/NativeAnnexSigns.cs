using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>从厨房或扩建间走到门前时，牌上写的是穿过这扇门将进入的房间。</summary>
internal static class AnnexSigns
{
    private const string Group = "RatLab · Annex signs";

    internal delegate void MountSign(Transform frame, Vector3 outside, Func<string> text);

    internal static void Place(Transform parent, int room) => Install(parent, mount =>
    {
        var trim = Find("RatLab · Native doorways");
        var west = Door(NativeDoorways.Office);
        var south = Door(NativeDoorways.Store);
        if (NativeReorder.WithDispatch)
        {
            // 三间原房保持原名。每扇门在配货间一侧标明出去后到达的房间。
            var kitchen = Door(NativeDispatch.Kitchen);
            static string Dispatch() => NativeDispatch.Name;
            mount(west, Vector3.forward, Dispatch);
            mount(south, Vector3.right, Dispatch);
            mount(kitchen, Vector3.right, Dispatch);
            mount(west, Vector3.back, static () => Location.BackOffice.TranslateEnum());
            mount(south, Vector3.left, static () => Location.StorageRoom.TranslateEnum());
            mount(kitchen, Vector3.left, static () => Location.Kitchen.TranslateEnum());
        }
        else
        {
            bool office = room is 2 or 5;
            string Added() => AnnexNames.Added(room);
            string Original() => AnnexNames.Original(room);
            mount(west, Vector3.forward, Added);
            mount(south, Vector3.right, Added);
            mount(office ? west : south, office ? Vector3.back : Vector3.left, Original);
            mount(Find(office ? "WorkingDoor (7)/doorframe" : "doorframe (1)"),
                office ? Vector3.right : Vector3.forward, Original);
        }

        Transform Door(Vector3 point)
        {
            foreach (Transform item in trim)
                if ((item.position - point).sqrMagnitude < .0001f && item.Find("Cube.330"))
                    return item;
            throw new InvalidOperationException($"Missing annex doorframe at {point}.");
        }
    });

    internal static void Install(Transform parent, Action<MountSign> arrange)
    {
        if (parent.Find(Group))
            return;
        var group = new GameObject(Group);
        group.transform.SetParent(parent, false);
        try
        {
            var board = Find("special_sign (1)");
            var paper = Find("Prikbord/postit (2)");
            var mesh = board.GetComponent<MeshFilter>().sharedMesh;
            var wood = board.GetComponent<MeshRenderer>();
            var blank = paper.GetComponent<MeshRenderer>().sharedMaterial;
            var sample = paper.GetComponentInChildren<TextMeshPro>(true);
            if (!mesh || mesh.subMeshCount != 2 || !wood || !wood.sharedMaterial || !blank ||
                blank.name != "postitempty" || !sample)
                throw new InvalidOperationException("Missing restaurant sign frame or blank note.");

            // 原牌第二个材质槽有印刷图案，只换成布告板的空白便签。纸面在木框内，字随纸面定位。
            var materials = new[] { wood.sharedMaterial, blank };
            var face = mesh.GetSubMesh(1).bounds;
            var size = mesh.bounds.size;
            // 牌框横放，局部 Z 为宽、X 为高。办公室门心到书柜只有 59 cm，左右各留 5 cm。
            var scale = new Vector3(.36f / size.x, .02f / size.y, 1.08f / size.z);
            var labels = group.AddComponent<Captions>();
            arrange(Mount);
            labels.Bind();

            void Mount(Transform frame, Vector3 outside, Func<string> text)
            {
                // 木门套厚度不同。以门楣外表面为准，下沿高于净空，正反两面分别朝向来人。
                var bounds = frame.GetComponent<MeshRenderer>().bounds;
                var center = bounds.center + Vector3.up * (bounds.extents.y - .01f) +
                    Vector3.Scale(outside, bounds.extents) + outside * .011f;
                var rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, -outside), -outside);
                var sign = new GameObject("RatLab · Door sign");
                sign.transform.SetParent(group.transform, false);
                sign.transform.localScale = scale;
                sign.transform.SetPositionAndRotation(center - rotation * Vector3.Scale(mesh.bounds.center, scale), rotation);
                sign.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = sign.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = materials;
                renderer.renderingLayerMask = wood.renderingLayerMask;
                renderer.allowOcclusionWhenDynamic = false;

                var item = new GameObject("Label", typeof(RectTransform));
                item.transform.SetParent(group.transform, false);
                var label = item.AddComponent<TextMeshPro>();
                var rect = label.rectTransform;
                rect.SetPositionAndRotation(sign.transform.TransformPoint(face.center) + outside * .002f,
                    Quaternion.LookRotation(-outside));
                rect.localScale = Vector3.one * .1f;
                rect.sizeDelta = new Vector2(face.size.z * scale.z, face.size.x * scale.x) * 9f;
                label.color = sample.color;
                label.alignment = TextAlignmentOptions.Center;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.enableAutoSizing = true;
                label.fontSizeMin = 5;
                label.fontSizeMax = 26;
                label.richText = false;
                label.GetComponent<MeshRenderer>().allowOcclusionWhenDynamic = false;
                labels.Items.Add((label, text));
            }
        }
        catch (Exception error)
        {
            // 装饰缺失不影响开门或建图确认。
            group.SetActive(false);
            Object.Destroy(group);
            Debug.LogWarning($"[RatLab.Rooms] Annex signs unavailable: {error}");
        }
    }

    private static Transform Find(string path)
    {
        var item = GameObject.Find("/" + path);
        return item ? item.transform : throw new InvalidOperationException($"Missing restaurant landmark: {path}.");
    }

    private sealed class Captions : MonoBehaviour
    {
        internal readonly List<(TextMeshPro Label, Func<string> Text)> Items = new(6);
        private SokLoc _language;

        internal void Bind()
        {
            Translate();
            _language = SokLoc.instance;
            if (_language != null)
                _language.LanguageChanged += Translate;
        }

        private void Translate()
        {
            var fonts = FontManager.instance;
            var font = fonts.GetFont(FontType.World);
            foreach (var (label, text) in Items)
            {
                label.font = font;
                label.fontSharedMaterial = fonts.WorldFontMaterial;
                label.text = text();
            }
        }

        private void OnDisable()
        {
            if (_language != null)
                _language.LanguageChanged -= Translate;
            _language = null;
        }
    }
}
