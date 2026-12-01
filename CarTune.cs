using System;
using GTA;

namespace ThaiCarTune
{
    public class CarTune : Script
    {
        // ปรับตัวเลขตรงนี้ได้
        const float TorqueMult = 1.6f;   // แรงต้น/ออกตัว (1.0 = ปกติ)
        const float PowerMult = 1.1f;    // กำลังเครื่อง/ความเร็วปลาย

        // หมวดรถที่จะจูน
        static readonly VehicleClass[] Classes =
        {
            VehicleClass.SportsClassics, VehicleClass.Sports, VehicleClass.Super
        };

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
            if (p == null || !p.IsInVehicle()) return;

            Vehicle v = p.CurrentVehicle;
            if (v == null || v.Driver != p || !IsTarget(v)) return;

            v.EngineTorqueMultiplier = TorqueMult;
            v.EnginePowerMultiplier = PowerMult;
        }
    }
}
