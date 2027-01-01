using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

// 四边同时泛红，没有方向和目标标记。声音只在本机镜头处播放一次。
internal sealed class DuelWarningFlash : Graphic
{
    private static DuelWarningFlash _flash;
    private RatController _rat;
    private uint _epoch;
    private ulong _actor;
    private double _until, _expires;

    internal static void Play(RatController rat, double until, bool flash)
    {
        Clear();
        Sound();
        var canvas = GameCanvas.instance;
        if (!flash || !canvas || canvas.ShowLoadingScreen || canvas.CurrentScreen is not GameScreen screen)
            return;

        var rect = HudArt.Rect(screen.transform, "RatLab Duel Warning", HudArt.Mid, 0, 0, 0, 0);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.SetAsFirstSibling();
        _flash = rect.gameObject.AddComponent<DuelWarningFlash>();
        _flash.raycastTarget = false;
        _flash._rat = rat;
        _flash._epoch = Session.Epoch;
        _flash._actor = rat.NetworkObjectId;
        _flash._until = until;
        _flash._expires = Time.unscaledTimeAsDouble + BeamRules.Seconds;
        _flash.LateUpdate();
    }

    private static void Sound()
    {
        var rig = GameCamera.instance;
        if (!rig || !rig.Cam)
            return;
        var sound = FMODUnity.RuntimeManager.PathToEventReference("event:/Interactions/CableZap/Success");
        if (sound.IsNull)
            return;
        FMOD.Studio.EventInstance instance;
        try
        {
            instance = FMODUnity.RuntimeManager.CreateInstance(sound);
        }
        catch (FMODUnity.EventNotFoundException)
        {
            // 音效库尚未就绪时，仍显示允许的红边，不中断房主的锁定。
            return;
        }
        if (!instance.isValid())
            return;
        try
        {
            var point = FMODUnity.RuntimeUtils.To3DAttributes(rig.Cam.transform.position);
            if (instance.set3DAttributes(point) == FMOD.RESULT.OK && instance.setVolume(.25f) == FMOD.RESULT.OK)
                instance.start();
        }
        finally
        {
            instance.release();
        }
    }

    internal static void Clear()
    {
        HudArt.DestroyOwned(_flash);
        _flash = null;
    }

    private void LateUpdate()
    {
        if (!_rat || !_rat.IsOwner || Session.Epoch != _epoch || !LocalView.TryGetActorFrame(_rat, out _) ||
            _rat.NetworkObjectId != _actor || GameManager.instance.GetControlledPlayerController() != _rat ||
            Duel.Contains(_rat) || !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen screen ||
            screen.transform != transform.parent || GameCanvas.instance.ShowLoadingScreen ||
            !SharedGameSettings.Current.ThunderEnabled)
        {
            Clear();
            return;
        }
        // 迟到只播剩余时长，本机校时也不能把这一闪拉长到超过锁定窗口。
        double left = System.Math.Min(_until - _rat.NetworkManager.ServerTime.Time, _expires - Time.unscaledTimeAsDouble);
        if (left <= 0)
            Clear();
        else
            canvasRenderer.SetAlpha(.8f * Mathf.Clamp01((float)left / BeamRules.Seconds));
    }

    // 两圈之间的四片色带共用角点，避免四角叠加变亮。淡出只改 CanvasRenderer 的透明度。
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = rectTransform.rect;
        float depth = Mathf.Min(rect.width, rect.height) * .085f;
        for (int ring = 0; ring <= 2; ring++)
        {
            float inset = depth * ring * .5f;
            var red = new Color32(255, 36, 24, (byte)(ring == 0 ? 255 : ring == 1 ? 64 : 0));
            mesh.AddVert(new Vector2(rect.xMin + inset, rect.yMin + inset), red, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMin + inset, rect.yMax - inset), red, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax - inset, rect.yMax - inset), red, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax - inset, rect.yMin + inset), red, Vector2.zero);
            if (ring == 0)
                continue;
            int start = (ring - 1) * 4;
            for (int edge = 0; edge < 4; edge++)
            {
                int a = start + edge, b = start + (edge + 1) % 4;
                mesh.AddTriangle(a, b, b + 4);
                mesh.AddTriangle(a, b + 4, a + 4);
            }
        }
    }
}
