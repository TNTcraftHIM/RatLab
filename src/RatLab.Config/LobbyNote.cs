using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Config;

/// <summary>每位玩家本地的大厅便签。只读原场景的排版，不参与网络生成或物理交互。</summary>
internal sealed class LobbyNote
{
    private Transform _note, _slot;
    private BoxCollider _slotBox;
    private Material _ink;
    private TextMeshPro _prompt;
    private InputController _bindingInput;
    private string _binding, _bindingLanguage;
    private bool _bindingController, _wasFocused;
    private float _nextBuildAttempt, _nextBindingCheck;

    public void Update(bool enabled)
    {
        if (!enabled && !_ink)
        {
            _wasFocused = false;
            return;
        }
        var game = GameManager.instance;
        if (!game || game.CurrentGameState.Value != GameState.InLobby)
        {
            _nextBuildAttempt = 0f;
            _wasFocused = false;
            if (_ink)
                Clear();
            return;
        }
        if (_ink && (!_note || !_slot || !_slotBox))
            Clear();
        if (!enabled)
        {
            _wasFocused = false;
            if (_note && _note.gameObject.activeSelf)
                _note.gameObject.SetActive(false);
            return;
        }
        if (!_note)
        {
            if (Time.unscaledTime < _nextBuildAttempt)
                return;
            if (!Build())
            {
                _nextBuildAttempt = Time.unscaledTime + 0.5f;
                return;
            }
            _nextBuildAttempt = 0f;
        }

        // 测试分支原本就有第三张便签。等原版 Update 决定其可见性后再让出位置。
        var position = _slot.position + (_slot.gameObject.activeInHierarchy ? Vector3.up * .207f : Vector3.zero);
        if (_note.position != position)
            _note.position = position;
        if (!_note.gameObject.activeSelf)
            _note.gameObject.SetActive(true);

        var input = InputController.instance;
        bool focused = input && game.GetControlledPlayerController() is RatController rat && AimedAt(rat);
        if (_prompt.gameObject.activeSelf != focused)
            _prompt.gameObject.SetActive(focused);
        if (!focused)
        {
            _wasFocused = false;
            return;
        }
        bool controller = input.CurrentSchemeIsController;
        string language = TextTable.Language;
        bool languageChanged = _bindingLanguage != language;
        if (!_wasFocused || _binding == null || !ReferenceEquals(_bindingInput, input) ||
            _bindingController != controller || languageChanged ||
            Time.unscaledTime >= _nextBindingCheck)
        {
            _wasFocused = true;
            _bindingInput = input;
            _bindingController = controller;
            _bindingLanguage = language;
            _nextBindingCheck = Time.unscaledTime + 0.5f;
            string binding = input.GetActionDisplayString(InteractionKey.Use);
            if (_binding != binding || languageChanged)
            {
                _binding = binding;
                _prompt.text = Plugin.Copy.Format("note.open", binding);
            }
        }
        if (input.GetInteractionStartTriggered(InteractionKey.Use))
            Panel.OpenSettings();
    }

    private bool AimedAt(RatController rat)
    {
        if (!rat.CanControlCharacter() || !rat.InFirstPersonVar.Value || rat.IsStunnedOrDead() || rat.IsHeldByChef)
            return false;
        foreach (var other in rat.PossibleInteractables)
            if (other && other.InteractionKey == InteractionKey.Use)
                return false;

        var eye = rat.FirstPersonCameraPosition;
        var ray = new Ray(eye.position, eye.forward);
        // 读取原版便签的局部命中框，设置贴纸本身无需加入物理场景。
        var box = _slotBox;
        if (!box)
            return false;
        var plane = new Plane(_note.forward, _note.TransformPoint(box.center));
        if (!plane.GetSide(ray.origin) || !plane.Raycast(ray, out var distance) || distance > rat.MaxInteractDistance)
            return false;
        var contact = _note.InverseTransformPoint(ray.GetPoint(distance)) - box.center;
        if (Mathf.Abs(contact.x) > box.size.x * .5f || Mathf.Abs(contact.y) > box.size.y * .5f)
            return false;
        return !Physics.Raycast(ray, out _, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    private bool Build()
    {
        var nest = Object.FindAnyObjectByType<TestModeEnabler>();
        var fonts = FontManager.instance;
        if (!nest || !nest.TestModePostit || !fonts || !fonts.WorldFontShader)
            return false;

        var slot = nest.TestModePostit.transform;
        var invite = slot.parent.Find("InvitePostit");
        var slotBox = slot.GetComponent<BoxCollider>();
        if (!invite || !slotBox)
            return false;
        _slot = slot;
        _slotBox = slotBox;
        var source = invite.GetComponentInChildren<TextMeshPro>(true);
        _note = new GameObject("RatLab · 模组设置").transform;
        _note.SetParent(_slot.parent, false);
        _note.localScale = _slot.localScale;
        _note.localRotation = _slot.localRotation;
        _note.gameObject.AddComponent<MeshFilter>().sharedMesh = invite.GetComponent<MeshFilter>().sharedMesh;
        _note.gameObject.AddComponent<MeshRenderer>().sharedMaterials = invite.GetComponent<MeshRenderer>().sharedMaterials;

        // 使用独立材质，不修改原版便签的字体或着色器。
        var font = fonts.GetFont(FontType.World, TextTable.Language);
        _ink = new Material(font.material) { shader = fonts.WorldFontShader };
        Label(Plugin.Copy["note.title"], 0, source.fontSizeMax);
        _prompt = Label("", .055f, 21);
        return true;

        TextMeshPro Label(string caption, float drop, float size)
        {
            var text = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshPro>();
            text.transform.SetParent(_note, false);
            text.transform.localRotation = source.transform.localRotation;
            text.transform.localScale = source.transform.localScale;
            text.transform.localPosition = source.transform.localPosition +
                source.transform.localRotation * Vector3.down * (drop / _note.lossyScale.y);
            text.rectTransform.sizeDelta = source.rectTransform.sizeDelta;
            text.font = font;
            text.fontSharedMaterial = _ink;
            text.alignment = source.alignment;
            text.color = source.color;
            text.fontStyle = source.fontStyle;
            text.fontSize = text.fontSizeMax = size;
            // 标题和按键提示各占一行，长绑定名称也要给另一行留出位置。
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.fontSizeMin = Mathf.Min(source.fontSizeMin, size * .5f);
            text.enableAutoSizing = true;
            text.richText = false;
            text.text = caption;
            return text;
        }
    }

    internal void Clear()
    {
        if (_note)
        {
            _note.gameObject.SetActive(false);
            Object.Destroy(_note.gameObject);
        }
        Object.Destroy(_ink);
        _note = _slot = null;
        _slotBox = null;
        _ink = null;
        _prompt = null;
        _bindingInput = null;
        _binding = _bindingLanguage = null;
        _bindingController = _wasFocused = false;
        _nextBuildAttempt = _nextBindingCheck = 0f;
    }
}
