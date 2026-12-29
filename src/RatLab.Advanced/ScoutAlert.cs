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

    internal static void Hide()
    {
        _alpha = 0f;
        _edge = Edge.None;
        HudArt.Visible(_glow, false);
    }

    internal static void Draw(GameScreen screen, RatController rat, bool inCage)
    {
        var rig = GameCamera.instance;
        if (!rat || !rat.IsOwner || !rat.CharacterController || inCage || rat.IsStunnedOrDead() ||
            !RatStatus.Free(rat) || !rig || rig.InFreeModeOrEndOfGame || !rig.Cam || !rig.Cam.isActiveAndEnabled)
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

        float now = Time.unscaledTime;
        if (Visible(rat, chef, rig))
        {
            // 初次暴露时短促亮起，持续被看见时保留微光。掩体边缘短暂断视不反复闪烁。
            if (_alpha == 0f)
                _start = now;
            float target = Mathf.SmoothStep(.62f, .26f, (now - _start - .09f) / .38f);
            _alpha = Mathf.MoveTowards(_alpha, target, Time.unscaledDeltaTime * 7f);
            _lastSeen = now;
            _fadeFrom = _alpha;
            var offset = chef.CameraPositionTransform.position - rat.CharacterController.transform.position;
            Show(screen, Direction(rig.Cam.transform.right, offset));
        }
        else if (_alpha > 0f)
        {
            // 淡出只沿用断视前的方向，不能随墙后的厨师移动。
            _alpha = Mathf.SmoothStep(_fadeFrom, 0f, (now - _lastSeen) / .25f);
            if (_alpha > 0f)
                Show(screen, _edge);
            else
                Hide();
        }
    }

    // 厨师眼位独立同步。远端屏幕比例和最终镜头平滑未同步，按原版参考画幅估算视锥。
    private static bool Visible(RatController rat, ChefController chef, GameCamera rig)
    {
        var eye = chef.CameraPositionTransform.position;
        var hiding = rat.HideInObjectHelper;
        if (hiding && hiding.IsInObject && !hiding.VisibleToCamera(eye))
            return false;
        int mask = Scenery | chef.Bot.VisibilityMask | rat.VisibilityCheckMask;
        if (Physics.CheckSphere(eye, .01f, mask, QueryTriggerInteraction.Ignore))
            return false;
        var inverse = Quaternion.Inverse(chef.CameraPositionTransform.rotation);
        float height = Mathf.Tan(rig.ChefFov * Mathf.Deg2Rad * .5f);
        int count = 0;
        foreach (var point in rat.VisibilityCheckPoints)
        {
            if (!point)
                continue;
            var position = point.position;
            var local = inverse * (position - eye);
            if (!MoleView.OnScreen(local.x, local.y, local.z, rig.Cam.nearClipPlane, rig.Cam.farClipPlane,
                    height, ChefBot.BotAspect) ||
                Physics.Linecast(eye, position, out _, mask, QueryTriggerInteraction.Ignore))
                continue;
            if (++count == 2)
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

    private static void Show(GameScreen screen, Edge edge)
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
        HudArt.Visible(_glow, true);
        if (_edge != edge)
        {
            _edge = edge;
            _glow.SetVerticesDirty();
        }
        _glow.canvasRenderer.SetAlpha(_alpha);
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
