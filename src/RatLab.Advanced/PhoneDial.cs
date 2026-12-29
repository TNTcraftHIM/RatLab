using UnityEngine;

namespace RatLab.Advanced;

// 电话与便签按局次复原。整厅重排会临时撤销任务摆位，不能同时撤销本局号码。
internal static class PhoneDial
{
    private static (uint Epoch, PhoneInteractable Phone, string Original, string Number) _current;

    internal static bool Apply(uint epoch)
    {
        var game = GameManager.instance;
        if (epoch == 0 || !game || game.CurrentLevel is not { Id: LevelId.Restaurant })
        {
            Reset();
            return false;
        }
        if (_current.Epoch == epoch && _current.Phone && _current.Phone.IsSpawned &&
            _current.Phone.NetworkManager == game.NetworkManager)
            return true;

        Reset();
        var phones = Object.FindObjectsByType<PhoneInteractable>(FindObjectsSortMode.None);
        if (phones.Length != 1)
            return false;
        var phone = phones[0];
        if (!phone || !phone.IsSpawned || phone.NetworkManager != game.NetworkManager)
            return false;
        string number = PhoneNumber.Draw(phone.WantedNumber, phone.SecretNumber, epoch);
        if (number == null || !PhoneClue.ShowNumber(phone, number))
            return false;

        _current = (epoch, phone, phone.WantedNumber, number);
        phone.WantedNumber = number;
        return true;
    }

    internal static void Reset()
    {
        if (_current.Epoch == 0)
            return;
        if (_current.Phone && _current.Phone.WantedNumber == _current.Number)
            _current.Phone.WantedNumber = _current.Original;
        _current = default;
        PhoneClue.ClearNumber();
    }
}
