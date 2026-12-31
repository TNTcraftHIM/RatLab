namespace RatLab.Advanced;

/// <summary>查找本局当前在场的厨师本体。</summary>
internal static class Stealth
{
    internal static ChefController CurrentChef(GameManager game) =>
        game.ChefControllers.Find(chef => chef && chef.IsSpawned && chef.CharacterController);
}
