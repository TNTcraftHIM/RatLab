using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>每端按新割开的面粉袋喷一次粉。鼠身颜色只在本机改，幽影先写完本帧的透明度。</summary>
[DefaultExecutionOrder(10000)]
internal sealed class FlourDust : MonoBehaviour
{
    private const float Radius = 1.5f, Seconds = 15f;
    private static FlourDust _current;
    private int _seen;
    private readonly List<Coat> _coats = new();
    private readonly List<(SinkOverflow Sink, Renderer Basin, Renderer Stream)> _sinks = new();

    internal static void Receive(int status)
    {
        // 重发的进度不续时。若同一帧收到了几刀，每只新破的袋子都喷一次。
        uint fresh = (uint)(status & ~(_current ? _current._seen : 0));
        for (int i = 0; fresh != 0; i++, fresh >>= 1)
        {
            if ((fresh & 1) == 0)
                continue;
            var sack = FlourTask.Sack(i);
            if (!sack)
                continue;
            if (!_current)
                _current = new GameObject("RatLab · Flour").AddComponent<FlourDust>();
            _current._seen |= 1 << i;
            _current.Burst(sack.bounds.center);
        }
    }

    private void Awake()
    {
        foreach (var sink in FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None))
            _sinks.Add((sink, sink.WaterPlane ? sink.WaterPlane.GetComponentInChildren<Renderer>(true) : null,
                sink.Water ? sink.Water.GetComponentInChildren<Renderer>(true) : null));
    }

    private void Burst(Vector3 at)
    {
        // 原版 PickUpInteractable 吃完东西的烟和声音，大小沿用清理杂物那一团。
        var puff = Instantiate(PrefabManager.instance.SmokeEatParticlesPrefab, transform);
        puff.transform.position = at;
        puff.transform.localScale = Vector3.one * 2f;
        FMODUnity.RuntimeManager.PathToEventReference("event:/Interactions/SmokePuff").Play(at);
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || !rat.IsSpawned || !rat.RatAnimation || !rat.CharacterController ||
                rat.RatStateVar.Value == RatController.RatState.Dead)
                continue;
            var body = rat.CharacterController;
            if ((body.transform.TransformPoint(body.center) - at).sqrMagnitude > Radius * Radius)
                continue;
            var coat = _coats.Find(c => c.Rat == rat);
            if (coat == null)
                _coats.Add(coat = new Coat(rat));
            coat.Until = Time.time + Seconds;
        }
        enabled = _coats.Count != 0;
    }

    private bool Wet(Bounds body)
    {
        // 和原版 RatController.FixedUpdate 查同一个脚底点。水槽跟随本局实际位置和水位。
        var foot = body.center;
        foot.y = body.min.y;
        if (GameManager.instance.GetSurfaceDataAtPosition(foot).SurfaceType == SurfaceType.Water ||
            RestaurantMap.InWater(body))
            return true;
        foreach (var (sink, basin, stream) in _sinks)
            if (sink && sink.IsSpawned &&
                (sink.FillAmountVar.Value > 0f && Touches(basin) || sink.IsOpenVar.Value && Touches(stream)))
                return true;
        return false;

        bool Touches(Renderer water) => water && water.enabled && water.gameObject.activeInHierarchy &&
            water.bounds.Intersects(body);
    }

    private void LateUpdate()
    {
        for (int i = _coats.Count - 1; i >= 0; i--)
        {
            var coat = _coats[i];
            var rat = coat.Rat;
            if (GameManager.instance && Time.time < coat.Until && rat && rat.IsSpawned &&
                rat.RatStateVar.Value != RatController.RatState.Dead && rat.CharacterController &&
                (!rat.CharacterController.enabled || !Wet(rat.CharacterController.bounds)))
                coat.Show();
            else
            {
                coat.Restore();
                _coats.RemoveAt(i);
            }
        }
        enabled = _coats.Count != 0;
    }

    internal static void Reset()
    {
        if (_current)
        {
            _current.gameObject.SetActive(false);
            Destroy(_current.gameObject);
        }
        _current = null;
    }

    private void OnDisable()
    {
        foreach (var coat in _coats)
            coat.Restore();
        _coats.Clear();
    }

    private void OnDestroy()
    {
        if (_current == this)
            _current = null;
    }

    private sealed class Coat
    {
        private static readonly int Fur = Shader.PropertyToID("_FurColor"), Skin = Shader.PropertyToID("_SkinColor");
        internal readonly RatController Rat;
        internal float Until;
        private readonly List<(Renderer Mesh, MaterialPropertyBlock Original)> _parts = new();
        private readonly MaterialPropertyBlock _paint = new();
        private bool _painted;

        internal Coat(RatController rat)
        {
            Rat = rat;
            // 只改原版 SetSkin 管的网格，不换材质，也不打开第一人称或隐身时关闭的绘制。
            foreach (var mesh in rat.RatAnimation.RatRenderers)
            {
                if (!mesh)
                    continue;
                var original = new MaterialPropertyBlock();
                mesh.GetPropertyBlock(original);
                _parts.Add((mesh, original.isEmpty ? null : original));
            }
        }

        internal void Show()
        {
            foreach (var (mesh, _) in _parts)
            {
                if (!mesh)
                    continue;
                var material = mesh.sharedMaterial;
                bool tint = material && material.HasProperty(FadedLit.Tint);
                if (_painted && !tint)
                    continue;
                mesh.GetPropertyBlock(_paint);
                _paint.SetColor(Fur, Color.white);
                _paint.SetColor(Skin, Color.white);
                // 幽影换成 HDRP/Lit 时颜色和透明度在同一字段，只覆盖 RGB。
                if (tint)
                    _paint.SetColor(FadedLit.Tint, new Color(1f, 1f, 1f, material.GetColor(FadedLit.Tint).a));
                mesh.SetPropertyBlock(_paint);
            }
            _painted = true;
        }

        internal void Restore()
        {
            foreach (var (mesh, original) in _parts)
                if (mesh)
                    mesh.SetPropertyBlock(original);
        }
    }
}
