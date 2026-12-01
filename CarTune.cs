using System;
using GTA;
using GTA.Math;

namespace ThaiCarTune
{
    public class CarTune : Script
    {
        // ===== ปรับค่าตรงนี้ได้ =====
        const float TorqueMult  = 2.0f;   // แรงบิดเครื่อง (1.0 = ปกติ)
        const float PowerMult   = 15f;    // กำลังเครื่อง (หน่วยเปอร์เซ็นต์)
        const float LaunchBoost = 5.0f;   // แรงเร่งเสริมตอนออกตัว (m/s2) มาก = 0-100 เร็วขึ้น
        const float LaunchFade  = 55f;    // ความเร็ว (m/s) ที่แรงเสริมหมด (55 = ~200 km/h)
        const float GripRate    = 4.0f;   // กันท้ายสบัด/ไถล มาก = เกาะแน่น
        const float TurnRate    = 20f;    // เลี้ยวไวเพิ่ม (องศา/วินาที) ที่หักสุด
        const float BrakeBoost  = 6.0f;   // แรงเบรกเสริม (m/s2) มาก = หยุดเร็วขึ้น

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

        static float Clamp(float x, float lo, float hi)
        {
            return Math.Max(lo, Math.Min(hi, x));
        }

        void OnTick(object sender, EventArgs e)
        {
            Ped p = Game.Player.Character;
            if (p == null || !p.IsInVehicle()) { lastHandle = 0; return; }

            Vehicle v = p.CurrentVehicle;
            if (v == null || v.Driver != p) return;

            bool target = IsTarget(v);

            // แจ้งครั้งเดียวตอนขึ้นรถ
            if (v.Handle != lastHandle)
            {
                lastHandle = v.Handle;
                GTA.UI.Notification.PostTicker(
                    "CarTune " + (target ? "ON" : "skip") + ": " + v.ClassType, false);
            }

            if (!target) return;

            v.EngineTorqueMultiplier = TorqueMult;
            v.EnginePowerMultiplier = PowerMult;

            // ช่วยเฉพาะตอนล้อติดพื้น
            if (!v.IsOnAllWheels) return;

            float dt = Game.LastFrameTime;
            if (dt <= 0f || dt > 0.1f) return;

            Vector3 vel = v.Velocity;
            float speed = vel.Length();
            float fwdSpeed = Vector3.Dot(vel, v.ForwardVector);

            bool accel = Game.IsControlPressed(Control.VehicleAccelerate);
            bool brake = Game.IsControlPressed(Control.VehicleBrake);
            bool handbrake = Game.IsControlPressed(Control.VehicleHandbrake);

            // 1) ออกตัวแรง (แรงเสริมลดลงเรื่อยๆ ตามความเร็ว ไม่ดันความเร็วปลายเกินไป)
            if (accel && !brake && fwdSpeed > -1f)
            {
                float fade = Clamp(1f - speed / LaunchFade, 0f, 1f);
                vel += v.ForwardVector * (LaunchBoost * fade * dt);
            }

            // 2) เบรกดี (เฉพาะตอนไปข้างหน้า ไม่ไปยุ่งตอนถอยหลัง)
            if (brake && fwdSpeed > 2f)
            {
                float dec = Math.Min(BrakeBoost * dt, fwdSpeed);
                vel -= v.ForwardVector * dec;
            }

            // 3) กันท้ายสบัด/ไถลข้าง (ปล่อยอิสระตอนใช้เบรกมือ เพื่อให้ยังดริฟต์ได้)
            if (!handbrake && speed > 3f)
            {
                float lateral = Vector3.Dot(vel, v.RightVector);
                float k = Clamp(GripRate * dt, 0f, 1f);
                vel -= v.RightVector * (lateral * k);
            }

            v.Velocity = vel;

            // 4) เลี้ยวไวขึ้น (หมุนตัวรถเพิ่มตามที่หักพวงมาลัย)
            if (!handbrake && speed > 3f)
            {
                float steer = Game.GetControlValueNormalized(Control.VehicleMoveLeftRight);
                if (Math.Abs(steer) > 0.05f)
                {
                    float speedFactor = Clamp(speed / 10f, 0f, 1f);
                    float dir = fwdSpeed >= 0f ? 1f : -1f;
                    Vector3 rot = v.Rotation;
                    rot.Z -= steer * TurnRate * speedFactor * dir * dt;
                    v.Rotation = rot;
                }
            }
        }
    }
}
