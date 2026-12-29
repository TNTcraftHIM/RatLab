using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

/// <summary>警觉只在侦察员本机判断。沿用游戏画布，亮边不拦截输入，也不指示距离。</summary>
internal sealed class ScoutAlert : Graphic
{
    private enum Edge { None, Top, Right, Bottom, Left }

    private static readonly int Scenery = LayerMask.GetMask("Default", "DontPush", "Cage",
        "SmellovisionHighlight", "Item", "ItemNoHighlight");
    private static ScoutAlert _glow;
    private static Edge _edge;
    private static float _alpha, _start, _lastSeen, _fadeFrom;
    private static GameScreen _screen;
    private static RatController _rat;
    private static ChefController _chef;
    private static long _sample = -1;
    private static bool _visible;
    private static Vector3 _offset;

    internal static void Hide()
    {
        _screen = null;
        _rat = null;
        _chef = null;
        _sample = -1;
        _visible = false;
        ClearGlow();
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
        var chef = Stealth.CurrentChef(game);
        if (!chef || !chef.CameraPositionTransform || chef.IsBotVar.Value || Duel.Contains(chef) ||
            (!game.InTestModeVar.Value && chef.ControllingClientIdVar.Value != chef.OwnerClientId) ||
            LocalView.FullyHidden(chef))
        {
            Hide();
            return;
        }

        // 换屏或换人立即重查。只限制物理查询，本机转镜头和明暗过渡仍逐帧更新。
        if (_screen != screen || _rat != rat || _chef != chef)
        {
            Hide();
            _screen = screen;
            _rat = rat;
            _chef = chef;
        }
        long sample = (long)(Time.unscaledTimeAsDouble * 30d);
        if (_sample != sample)
        {
            _sample = sample;
            _visible = Visible(rat, chef, rig);
            // GetCurrentTeleport 会遍历鼠身附近的碰撞体。只有要亮起或正在淡出时才需确认。
            if ((_visible || _alpha > 0f) && rat.GetCurrentTeleport())
            {
                _visible = false;
                ClearGlow();
                return;
            }
            if (_visible)
                _offset = chef.CameraPositionTransform.position - rat.CharacterController.transform.position;
        }

        float now = Time.unscaledTime;
        if (_visible)
        {
            // 初次暴露时短促亮起，持续被看见时保留微光。掩体边缘短暂断视不反复闪烁。
            if (_alpha == 0f)
                _start = now;
            float target = Mathf.SmoothStep(.62f, .26f, (now - _start - .09f) / .38f);
            _fadeFrom = Mathf.MoveTowards(_alpha, target, Time.unscaledDeltaTime * 7f);
            _lastSeen = now;
            Show(screen, Direction(rig.Cam.transform.right, _offset), _fadeFrom);
        }
        else if (_alpha > 0f)
        {
            // 淡出只沿用断视前的方向，不能随墙后的厨师移动。
            float alpha = Mathf.SmoothStep(_fadeFrom, 0f, (now - _lastSeen) / .25f);
            if (alpha > 0f)
                Show(screen, _edge, alpha);
            else
                ClearGlow();
        }
    }

    // 厨师眼位独立同步。远端屏幕比例和最终镜头平滑未同步，按原版参考画幅估算视锥。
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
