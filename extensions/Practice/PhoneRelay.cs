using System.Collections.Generic;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

// 第二套桌面把原电话放在吧台，办公室台灯旁的矮柜空着，沿用这两个已验过的纸位。
internal static class PhoneRelay
{
    internal const int PaperSite = 9;
    // 练习房只在鼠眼靠近便签上的字时允许切换难度。沿用 1.0.0 的距离，待试玩。
    private const float ClueDistance = .75f;
    private static PhoneInteractable _phone;
    private static TextMeshPro _ink;
    private static System.Action _restore;
    private static string _prefix, _language, _hint;

    internal static bool Active => _restore != null;
    internal static bool Completed => Active && _phone && _phone.IsCompleted;
    internal static bool TwoDigits => _prefix?.Length == 8;
    internal static string Hint
    {
        get
        {
            if (!Active || Completed)
                return string.Empty;
            if (_hint == null || _language != TextTable.Language)
            {
                _language = TextTable.Language;
                _hint = Room.Lessons.Format(TwoDigits ? "relay.clue-two" : "relay.clue",
                    _prefix, Restaurant.SiteName(PaperSite));
            }
            return _hint;
        }
    }

    internal static bool Begin(bool twoDigits)
    {
        var game = GameManager.instance;
        int layout = Seating.Compose(0, 2);
        if (Active || !Round.Active || !game.InTestModeVar.Value || Room.Current != Course.Layout ||
            game.CurrentLevel.Id != LevelId.Restaurant || Restaurant.Layout != 0 ||
            Seating.Site(layout, 2) != 10 || Seating.Uses(layout, PaperSite))
            return false;
        var phone = Object.FindAnyObjectByType<PhoneInteractable>();
        var paper = GameObject.Find("/postit (1)");
        if (!phone || !phone.IsSpawned || !phone.IsOwner || !paper || !PhoneDial.Apply(Session.Epoch))
            return false;

        bool ready = false;
        try
        {
            _phone = phone;
            _ink = System.Array.Find(paper.GetComponentsInChildren<TextMeshPro>(), t => t.text == phone.WantedNumber);
            if (!SetClue(twoDigits))
                return false;
            _restore = Save(game, phone);
            phone.InputtedCode = LastInput(phone) = string.Empty;
            ResetTimer(phone) = WrongTimer(phone) = 0;
            phone.CompletedBy = null;
            phone.IsCompletedVar.Value = false;
            phone.PhoneStateVar.Value = PhoneInteractable.PhoneState.None;
            phone.IsCompletedVar.OnValueChanged += Finish;
            PracticeGoals.Replace((int)GameGoal.PrankCall);
            Restaurant.Apply(layout);
            if (Restaurant.Layout != layout)
                return false;

            // 只在开课和重练时站到便签前。玩家自己走去吧台，拨号仍走原生数字键。
            var start = Restaurant.Place(PaperSite) + new Vector3(-.17f, .125f, .11f);
            var look = paper.transform.position - start - Vector3.up * .085f;
            Exercises.Mice[0].TeleportTo(start, Quaternion.LookRotation(look));
            Physics.SyncTransforms();
            Exercises.SnapView();
            ready = true;
            return true;
        }
        finally
        {
            if (!ready)
                End();
        }
    }

    // 只在办公室便签旁换记忆难度。不能在吧台多看两位，也不能借此清空拨号或取消错号警报。
    internal static void ToggleDifficulty()
    {
        if (!Active || !_phone || !_phone.IsSpawned || Completed || !_ink ||
            !string.IsNullOrEmpty(_phone.InputtedCode) || _phone.PhoneStateVar.Value != PhoneInteractable.PhoneState.None)
            return;
        var rat = Exercises.Mice[0];
        if (!rat || !rat.IsControlled || !rat.CanControlCharacter() ||
            Vector3.Distance(rat.FirstPersonCameraPosition.position, _ink.transform.position) > ClueDistance)
            return;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (screen && SetClue(!TwoDigits))
            screen.InitializePlanElements();
    }

    // 先核对实际排出的字形，再把号码的另一段交给任务书。离课由 PhoneDial 一并撤下墨迹。
    private static bool SetClue(bool twoDigits)
    {
        string number = _phone.WantedNumber;
        if (!_ink || number?.Length != 10)
            return false;
        int split = twoDigits ? 8 : 6;
        string suffix = number.Substring(split);
        string before = _ink.text;
        _ink.text = suffix;
        _ink.ForceMeshUpdate();
        var info = _ink.textInfo;
        bool readable = info.characterCount == suffix.Length && info.lineCount == 1 && !_ink.isTextOverflowing;
        for (int i = 0; readable && i < suffix.Length; i++)
            readable = info.characterInfo[i].isVisible && info.characterInfo[i].character == suffix[i];
        if (!readable)
        {
            _ink.text = before;
            _ink.ForceMeshUpdate();
            return false;
        }
        _prefix = number.Substring(0, split);
        _hint = null;
        return true;
    }

    // 练习中原版不执行 CheckWinConditions。仅借用已完成集合划掉任务卡，不扣星或发奖。
    private static HashSet<GameGoal> Marks(GameManager game) =>
        AccessTools.FieldRefAccess<GameManager, HashSet<GameGoal>>(game, "hasCompleted");

    private static void Finish(bool before, bool after)
    {
        if (!after || !Active || !Round.Active)
            return;
        Marks(GameManager.instance).Add(GameGoal.PrankCall);
        GameCanvas.instance.GetScreen<GameScreen>().UpdateTodo();
    }

    private static ref string LastInput(PhoneInteractable phone) =>
        ref AccessTools.FieldRefAccess<PhoneInteractable, string>(phone, "lastInputtedCode");
    private static ref float ResetTimer(PhoneInteractable phone) =>
        ref AccessTools.FieldRefAccess<PhoneInteractable, float>(phone, "resetCodeTimer");
    private static ref float WrongTimer(PhoneInteractable phone) =>
        ref AccessTools.FieldRefAccess<PhoneInteractable, float>(phone, "wrongCodeTimer");

    private static System.Action Save(GameManager game, PhoneInteractable phone)
    {
        var goals = PracticeGoals.Snapshot();
        var input = (phone.InputtedCode, LastInput(phone), ResetTimer(phone), WrongTimer(phone));
        var state = (phone.CompletedBy, phone.IsCompleted, phone.PhoneStateVar.Value);
        bool marked = Marks(game).Remove(GameGoal.PrankCall);
        return () =>
        {
            if (phone)
                phone.IsCompletedVar.OnValueChanged -= Finish;
            if (!game || game != GameManager.instance || !Round.Active)
                return;
            if (phone && phone.IsSpawned)
            {
                (phone.InputtedCode, LastInput(phone), ResetTimer(phone), WrongTimer(phone)) = input;
                (phone.CompletedBy, phone.IsCompletedVar.Value, phone.PhoneStateVar.Value) = state;
            }
            if (marked)
                Marks(game).Add(GameGoal.PrankCall);
            else
                Marks(game).Remove(GameGoal.PrankCall);
            Restaurant.Apply(0);
            PracticeGoals.Replace(goals);
        };
    }

    internal static void End()
    {
        if (!Active && !_phone)
            return;
        var restore = _restore;
        _restore = null;
        _phone = null;
        _ink = null;
        _prefix = _language = _hint = null;
        PhoneDial.Reset();
        restore?.Invoke();
    }
}
