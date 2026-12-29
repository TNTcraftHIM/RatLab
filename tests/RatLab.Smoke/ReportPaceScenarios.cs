using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckReportPace()
    {
        ShepherdRound(3);
        Recruit(Runner);
        Fighter.CharacterController.transform.position = new Vector3(0, 0, 6);
        Scout.CharacterController.transform.position = new Vector3(1, 0, 6);
        int before = Bus.Sent.Count;
        GameCamera.instance.Cam.transform.eulerAngles = default;
        InputController.instance.taunt = true;
        Draw();
        var echoes = Effects(before, EffectKind.Echo);
        Require(echoes.Length == 2 && echoes[0].Cast.Start == echoes[1].Cast.Start,
            "one mole report marks two points with one deadline");
        Fighter.CharacterController.transform.position = Scout.CharacterController.transform.position = new Vector3(0, 0, -6);
        var active = Snapshot(Chef);
        AsGuest(Chef, messages =>
        {
            var body = Chef.CharacterController;
            var input = InputController.instance;
            var previous = input.Move;
            float walk = Chef.Acceleration, crouch = Chef.CrouchAcceleration;
            void Step(float factor, string reason, float speed = 2)
            {
                body.velocity = new Vector3(0, 5, speed);
                Chef.PhysicsTick();
                Require(Almost(Chef.WalkDuringStep, walk * factor) && Almost(Chef.CrouchDuringStep, crouch * factor) &&
                    Chef.Acceleration == walk && Chef.CrouchAcceleration == crouch, reason);
            }

            try
            {
                input.Move = new Vector3(0, 1);
                Step(1, "recruitment alone never speeds up the shepherd");
                foreach (var echo in echoes)
                    messages.Inject(0, echo.Bytes);
                Step(1, "standing at a wall is not travel toward a report", 0);
                Step(1.25f, "two fixed points grant one boost even after the rats run away");
                Step(1, "the previous step must actually approach the report", -2);
                input.Move = Vector3.zero;
                Step(1, "coasting without input cancels report speed");
                input.Move = new Vector3(0, -1);
                Step(1, "reverse input cancels report speed immediately");
                body.transform.forward = new Vector3(1);
                body.transform.right = new Vector3(0, 0, -1);
                input.Move = new Vector3(-1, 1);
                Step(1, "diagonal movement toward the point while facing away gives no speed");
                body.transform.forward = Vector3.forward;
                body.transform.right = new Vector3(1);
                input.Move = new Vector3(0, 1);
                var cheese = Chef.HoldCheese(4715);
                Step(1, "a carried item overrides report speed");
                DropAsGuest(cheese, Chef);
                Fighter.Grab(Chef);
                Step(1, "a captured rat also blocks report speed");
                Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
                body.transform.position = new Vector3(0, 0, 6);
                Step(1, "reaching or passing the point ends the boost");
                body.transform.position = Vector3.zero;
                float until = (float)echoes[0].Cast.Start;
                Tick(until - .125f);
                messages.Inject(0, active);
                Step(1.25f, "the guest still uses the original point before its deadline");
                Tick(until);
                messages.Inject(0, echoes[0].Bytes);
                Step(1, "the server deadline ends the boost even if the icon is fading or replayed");
            }
            finally
            {
                input.Move = previous;
            }
        });
    }
}
