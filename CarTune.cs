using System;
using GTA;

namespace ThaiCarTune
{
    public class CarTune : Script
    {
        // ปรับตัวเลขตรงนี้ได้
        const float TorqueMult = 2.5f;   // แรงต้น/ออกตัว (1.0 = ปกติ)
        const float PowerMult = 25f;     // กำลังเครื่อง (หน่วยเปอร์เซ็นต์)

        // หมวดรถที่จะจูน
        static readonly VehicleClass[] Classes =
        {
            VehicleClass.SportsClassics, VehicleClass.Sports, VehicleClass.Super
        };

        int lastHandle = 0;

        public CarTune()
        {
            Tick += OnTick;
            Interval = 0;
        }

        static bool IsTarget(Vehicle v)
        {
            return Array.IndexOf(Classes, v.ClassType) >= 0;
        }

        void OnTick(object sender, EventArgs e)
        {
            Ped p = Game.Player.Character;
            if (p == null || !p.IsInVehicle()) { lastHandle = 0; return; }

            Vehicle v = p.CurrentVehicle;
            if (v == null || v.Driver != p) return;

            bool target = IsTarget(v);

            if (v.Handle != lastHandle)
            {
                lastHandle = v.Handle;
                GTA.UI.Notification.PostTicker(
                    "CarTune " + (target ? "ON" : "skip") + ": " + v.ClassType, false);
            }

            if (!target) return;

            v.EngineTorqueMultiplier = TorqueMult;
            v.EnginePowerMultiplier = PowerMult;
        }
    }
}
