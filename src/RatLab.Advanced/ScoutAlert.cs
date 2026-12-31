using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

/// <summary>联机只显示厨师本人确认的警觉。亮边不拦截输入，也不指示距离。</summary>
internal sealed class ScoutAlert : Graphic
{
    private enum Edge { None, Top, Right, Bottom, Left }

    internal static readonly int Scenery = LayerMask.GetMask("Default", "DontPush", "Cage",
        "SmellovisionHighlight", "Item", "ItemNoHighlight");
    private static ScoutAlert _glow;
    private static Edge _edge;
    private static float _alpha, _start;
    private static (uint Epoch, double At) _latest;
    private static RatController _rat;
    private static ChefController _chef;
    private static long _sample = -1;
    private static bool _visible;
    private static Vector3 _offset;

    internal static bool Lit => _alpha > 0f;

    private static bool Fresh(double now, double sampledAt) =>
        now is >= 0 and < double.PositiveInfinity && sampledAt >= 0 && sampledAt <= now + .1d && now < sampledAt + .35d;

    internal static void Receive(ulong chefActor, ulong ratActor, double sampledAt, bool seen)
    {
        uint epoch = Session.Epoch;
        if (epoch == 0 || (_latest.Epoch == epoch && sampledAt <= _latest.At))
            return;
        var game = GameManager.instance;
        if (!Fresh(game.NetworkManager.ServerTime.Time, sampledAt) ||
            game.GetControlledPlayerController() is not RatController rat || !rat || !rat.IsOwner ||
            !LocalView.TryGetState(rat, out var state) || state.Job != Job.Scout || rat.NetworkObjectId != ratActor)
            return;
        var chef = Stealth.CurrentChef(game);
        if (!chef || chef.NetworkObjectId != chefActor)
            return;

        // 收到断视后仍记住采样时刻，防止迟到的旧亮边在同一局复现。
        _latest = (epoch, sampledAt);
        if (!seen || !chef.CameraPositionTransform || !rat.CharacterController || LocalView.FullyHidden(chef))
        {
            Hide();
            return;
        }
        if (_rat != rat || _chef != chef)
            Hide();
        _rat = rat;
        _chef = chef;
        _visible = true;
        // 只在收到可见确认时取一次本机已有的方向，断视前不追踪墙后移动。
        _offset = chef.CameraPositionTransform.position - rat.CharacterController.transform.position;
    }

    internal static void Hide()
    {
        _rat = null;
        _chef = null;
        _sample = -1;
        _visible = false;
        ClearGlow();
    }

    internal static void Reset()
    {
        Hide();
        HudArt.DestroyOwned(_glow);
        _glow = null;
        _alpha = _start = 0f;
        _edge = Edge.None;
        _offset = Vector3.zero;
        if (Session.Epoch == 0)
            _latest = default;
    }

    private static void ClearGlow()
    {
        if (_edge == Edge.None)
            return;
        _alpha = 0f;
        _edge = Edge.None;
        HudArt.Visible(_glow, false);
    }

    internal static void Draw(GameScreen screen, RatController rat, bool inCage)
    {
        var rig = GameCamera.instance;
        if (!rat || !rat.IsOwner || !rat.CharacterController || inCage || rat.IsStunnedOrDead() ||
            rat.IsHeldByChef || rat.EnteredObject || Duel.Contains(rat) ||
            !rig || rig.InFreeModeOrEndOfGame || !rig.Cam || !rig.Cam.isActiveAndEnabled)
        {
            Hide();
            return;
        }
        var game = GameManager.instance;
        bool practice = game.InTestModeVar.Value;
        // 联机由 Receive 确认可见后才需要复核厨师。练习房仍要主动观察。
        var chef = practice || _visible ? Stealth.CurrentChef(game) : null;
        if (!chef || !chef.CameraPositionTransform || chef.IsBotVar.Value || Duel.Contains(chef) ||
            (!practice && chef.ControllingClientIdVar.Value != chef.OwnerClientId) ||
            LocalView.FullyHidden(chef))
        {
            Hide();
            return;
        }

        if (!practice && (_rat != rat || _chef != chef || _latest.Epoch != Session.Epoch ||
            !Fresh(game.NetworkManager.ServerTime.Time, _latest.At)))
        {
            Hide();
            return;
        }
        if (practice && (_rat != rat || _chef != chef))
        {
            Hide();
            _rat = rat;
            _chef = chef;
        }
        long sample = (long)(Time.unscaledTimeAsDouble * 30d);
        if (_sample != sample)
        {
            _sample = sample;
            if (practice)
            {
                _visible = Visible(rat, chef, rig);
                if (_visible)
                    _offset = chef.CameraPositionTransform.position - rat.CharacterController.transform.position;
            }
            if (_visible && rat.GetCurrentTeleport())
            {
                Hide();
                return;
            }
        }
        if (!_visible)
        {
            ClearGlow();
            return;
        }
        // 持续收到确认不会反复闪烁，本机转镜头和明暗变化仍逐帧更新。
        float now = Time.unscaledTime;
        if (_alpha == 0f)
            _start = now;
        float target = Mathf.SmoothStep(.62f, .26f, (now - _start - .09f) / .38f);
        Show(screen, Direction(rig.Cam.transform.right, _offset),
            Mathf.MoveTowards(_alpha, target, Time.unscaledDeltaTime * 7f));
    }

    // 练习房陪练没有独立屏幕，沿用原版参考画幅估算。联机缺报时不走这条路径。
    private static bool Visible(RatController rat, ChefController chef, GameCamera rig)
    {
        var eye = chef.CameraPositionTransform.position;
        int mask = Scenery | chef.Bot.VisibilityMask | rat.VisibilityCheckMask;
        var inverse = Quaternion.Inverse(chef.CameraPositionTransform.rotation);
        float height = Mathf.Tan(rig.ChefFov * Mathf.Deg2Rad * .5f);
        float near = rig.Cam.nearClipPlane, far = rig.Cam.farClipPlane;
        bool checkedEye = false;
        int count = 0;
        foreach (var point in rat.VisibilityCheckPoints)
        {
            if (!point)
                continue;
            var position = point.position;
            var local = inverse * (position - eye);
            if (!MoleView.OnScreen(local.x, local.y, local.z, near, far, height, ChefBot.BotAspect))
                continue;
            // 背向时无需查询遮挡。眼位和藏身物对这一批可见点只检查一次。
            if (!checkedEye)
            {
                var hiding = rat.HideInObjectHelper;
                if ((hiding && hiding.IsInObject && !hiding.VisibleToCamera(eye)) ||
                    Physics.CheckSphere(eye, .01f, mask, QueryTriggerInteraction.Ignore))
                    return false;
                checkedEye = true;
            }
            if (!Physics.Linecast(eye, position, out _, mask, QueryTriggerInteraction.Ignore) && ++count == 2)
                return true;
        }
        return false;
    }

    // 以鼠身为中心，只取本人镜头的水平朝向，第三人称绕看时仍与屏幕一致。
    private static Edge Direction(Vector3 right, Vector3 offset)
    {
        right.y = 0f;
        float x = Vector3.Dot(offset, right);
        float z = Vector3.Dot(offset, Vector3.Cross(right, Vector3.up));
        if (Mathf.Abs(x) > Mathf.Abs(z))
            return x > 0f ? Edge.Right : Edge.Left;
        return z >= 0f ? Edge.Top : Edge.Bottom;
    }

    private static void Show(GameScreen screen, Edge edge, float alpha)
    {
        if (!_glow || _glow.transform.parent != screen.transform)
        {
            HudArt.DestroyOwned(_glow);
            var rect = HudArt.Rect(screen.transform, "RatLab Scout Alert", HudArt.Mid, 0, 0, 0, 0);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.SetAsFirstSibling();
            _glow = rect.gameObject.AddComponent<ScoutAlert>();
            _glow.raycastTarget = false;
        }
        else if (_edge == edge && _alpha == alpha)
            return;
        HudArt.Visible(_glow, true);
        if (_edge != edge)
        {
            _edge = edge;
            _glow.SetVerticesDirty();
        }
        _alpha = alpha;
        _glow.canvasRenderer.SetAlpha(alpha);
    }

    // 单条渐隐色带。只有换边或画布改尺寸才重绘网格，淡入淡出只改原生 CanvasRenderer。
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = rectTransform.rect;
        var normal = _edge switch
        {
            Edge.Top => Vector2.up,
            Edge.Right => Vector2.right,
            Edge.Bottom => Vector2.down,
            _ => Vector2.left
        };
        var along = new Vector2(normal.y, -normal.x);
        float width = normal.x == 0f ? rect.width : rect.height;
        float height = normal.x == 0f ? rect.height : rect.width;
        float depth = Mathf.Min(rect.width, rect.height) * .085f;
        const int columns = 24, rows = 6;
        for (int row = 0; row <= rows; row++)
        {
            float y = (float)row / rows;
            var center = rect.center + normal * (height * .5f - y * depth);
            for (int column = 0; column <= columns; column++)
            {
                float x = 2f * column / columns - 1f;
                float strength = (1f - x * x) * (1f - y);
                var color = new Color32(255, 185, 76, (byte)(255f * strength * strength));
                mesh.AddVert(center + along * (width * .4f * x), color, Vector2.zero);
                if (row == 0 || column == 0)
                    continue;
                int i = mesh.currentVertCount - 1;
                mesh.AddTriangle(i - columns - 2, i - columns - 1, i);
                mesh.AddTriangle(i - columns - 2, i, i - 1);
            }
        }
    }
}
