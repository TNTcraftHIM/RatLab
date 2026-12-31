using System.Linq;
using RatLab.API;

// Rules of the board itself. The modules are registered here, so no bundled setting has to change.
internal static partial class Scenarios
{
    private static void CheckBoardRules()
    {
        Draw();
        if (!UiProbe.Expanded)
            Draw("panel");
        CheckResetOrder();
        CheckTabOwnerFirst();
    }

    // A switch that defaults to off hides its rows as soon as a reset turns it off.
    // Those rows have to be back at their defaults by then, also behind a second switch.
    private static void CheckResetOrder()
    {
        bool outer = false, inner = false;
        int amount = 3, deep = 3;
        void Rows(Panel panel)
        {
            outer = panel.Toggle("外层开关", outer, false);
            if (!outer)
                return;
            amount = panel.Step("外层数值", amount, 0, 9, 1, 1, 3);
            inner = panel.Toggle("里层开关", inner, false);
            if (inner)
                deep = panel.Step("里层数值", deep, 0, 9, 1, 1, 3);
        }
        void Change()
        {
            outer = inner = true;
            amount = deep = 7;
        }
        string Found() => $"found {outer}/{amount}/{inner}/{deep}";
        bool Clean() => !outer && !inner && amount == 3 && deep == 3;

        using (Panel.RegisterOptions("test.reset", "恢复顺序", Rows))
        {
            Draw();
            OpenTab("more");
            Pick("恢复顺序");
            Change();
            ResetEntry();
            Require(Clean(), "the reset of one entry also restores the rows behind the switches it turns off, " + Found());
            Change();
            ResetTab();
            Require(Clean(), "the reset of a tab also restores the rows behind the switches it turns off, " + Found());
            // Resetting everything would also touch the bundled settings, so try it where the test owns every row.
            if (_qol == null && _advanced == null)
                using (Panel.RegisterOptions("test.match", "本局", panel => panel.Tab("match", tab => tab.Card("test", card => card.Note("test")))))
                {
                    Change();
                    Draw();
                    ResetAll();
                    Require(Clean(), "resetting everything also restores the rows behind the switches it turns off, " + Found());
                }
            Recount();
            Require(UiProbe.ChangedTabs.Count == 0, "nothing counts as changed after the resets");
        }
        Draw();
    }

    // A mod with others filed under it gets a tab of its own. Its own page comes first on that tab,
    // whatever the order of the plugin GUIDs.
    private static void CheckTabOwnerFirst()
    {
        using (Panel.RegisterOptions("test.a-cart", null, "奶酪车", panel => panel.Note("cart"), "test.z-base"))
        using (Panel.RegisterOptions("test.z-base", "载具基座", panel => panel.Note("base")))
        {
            Draw();
            Require(Draw("tab:载具基座") && UiProbe.Tab == "载具基座", "a mod with another one filed under it opens its own tab");
            Require(UiProbe.Items.SequenceEqual(new[] { "载具基座", "奶酪车" }) && UiProbe.Pane == "载具基座",
                "the owner of a tab is listed first and shown first, found " + string.Join("/", UiProbe.Items));
        }
        Draw();
    }
}
