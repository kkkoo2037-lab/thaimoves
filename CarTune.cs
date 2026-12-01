using System;
using GTA;
using GTA.Math;

namespace ThaiCarTune
{
    public class CarTune : Script
    {
        // ===== ปรับค่าตรงนี้ได้ =====
        // ออกตัว
        const float LaunchBoost    = 9.0f;   // แรงเสริมออกตัว m/s2 (มาก = พุ่งเร็ว)
        const float LaunchFadeSpd  = 35f;    // ความเร็ว m/s ที่แรงออกตัวหมด (35 = ~125 km/h)
        const float LowSpeedTorque = 0.6f;   // แรงบิดล้อตอนออกตัว (ต่ำ = ล้อไม่ฟรี)
        const float HighSpeedTorque= 2.5f;   // แรงบิดตอนวิ่งแล้ว
        // ความเร็วสูง
        const float TopSpeedKmh    = 350f;   // ความเร็วปลาย km/h (ตั้ง 300-400 ได้)
        const float HighSpeedBoost = 16.0f;  // แรงไล่ความเร็วช่วง 100-300 m/s2 (มาก = ขึ้น 200-300 เร็ว)
        // คุมรถ
        const float GripRate       = 2.0f;   // กันท้ายสบัด (มาก = เกาะแน่น)
        const float Downforce      = 0.0004f;// ดาวน์ฟอร์ซ กันรถลอยที่ความเร็วสูง
        // เลี้ยว
        const float MaxYawDeg      = 70f;    // อัตราเลี้ยวสูงสุด องศา/วินาที (ความเร็วต่ำ)
        const float MaxLatAccel    = 25f;    // แรงเลี้ยวข้างสูงสุด m/s2
        const float SteerSign      = 1f;     // ถ้ารถเลี้ยวกลับด้าน ให้เปลี่ยนเป็น -1f
        const float SteerSmooth    = 12f;    // ความนุ่มของพวงมาลัย (ต่ำ = นุ่ม กันกระตุกตอนหักรัว)
        // เบรก
        const float BrakeBoost     = 8.0f;   // แรงเบรกเสริม m/s2 (มาก = หยุดเร็ว)

        static readonly VehicleClass[] Classes =
        {
            VehicleClass.SportsClassics, VehicleClass.Sports, VehicleClass.Super
        };

        int lastHandle = 0;
        float steerS = 0f;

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
            if (p == null || !p.IsInVehicle()) { lastHandle = 0; steerS = 0f; return; }

            Vehicle v = p.CurrentVehicle;
            if (v == null || v.Driver != p) return;

            bool target = IsTarget(v);

            if (v.Handle != lastHandle)
            {
                lastHandle = v.Handle;
                steerS = 0f;
                GTA.UI.Notification.PostTicker(
                    "CarTune " + (target ? "ON" : "skip") + ": " + v.ClassType, false);
            }

            if (!target) return;

            Vector3 vel = v.Velocity;
            float speed = vel.Length();
            float fwdSpeed = Vector3.Dot(vel, v.ForwardVector);

            // แรงบิดล้อ: ต่ำตอนออกตัว (ล้อไม่ฟรี) -> สูงเมื่อวิ่งแล้ว
            float t = Clamp((speed - 6f) / 14f, 0f, 1f);
            v.EngineTorqueMultiplier = LowSpeedTorque + (HighSpeedTorque - LowSpeedTorque) * t;
            v.EnginePowerMultiplier = 15f;

            float dt = Game.LastFrameTime;
            if (dt <= 0f || dt > 0.1f) return;

            // พวงมาลัยนุ่มขึ้น กันกระตุกตอนหักซ้ายขวารัวๆ
            float steerRaw = Game.GetControlValueNormalized(Control.VehicleMoveLeftRight);
            steerS += (steerRaw - steerS) * Clamp(SteerSmooth * dt, 0f, 1f);

            // ลอยกลางอากาศไม่ช่วย
            if (v.IsInAir) return;

            bool accel = Game.IsControlPressed(Control.VehicleAccelerate);
            bool brake = Game.IsControlPressed(Control.VehicleBrake);
            bool handbrake = Game.IsControlPressed(Control.VehicleHandbrake);
            float topMs = TopSpeedKmh / 3.6f;

            // 1) ออกตัวพุ่ง + ไล่ความเร็วสูงถึงเป้า
            if (accel && !brake && fwdSpeed > -1f)
            {
                float launch = LaunchBoost * Clamp(1f - speed / LaunchFadeSpd, 0f, 1f);
                float high = HighSpeedBoost * Clamp(speed / 12f, 0f, 1f)
                                            * Clamp((topMs - speed) / 10f, 0f, 1f);
                vel += v.ForwardVector * ((launch + high) * dt);
            }

            // 2) เบรกแรง (เฉพาะตอนไปข้างหน้า)
            if (brake && fwdSpeed > 2f)
            {
                float dec = Math.Min(BrakeBoost * dt, fwdSpeed);
                vel -= v.ForwardVector * dec;
            }

            // 3) กันท้ายสบัด (เบาลงตอนหักเลี้ยว ปล่อยอิสระตอนใช้เบรกมือ)
            if (!handbrake && speed > 3f)
            {
                float lateral = Vector3.Dot(vel, v.RightVector);
                float k = Clamp(GripRate * dt * (1f - 0.7f * Math.Abs(steerS)), 0f, 1f);
                vel -= v.RightVector * (lateral * k);
            }

            // 4) ดาวน์ฟอร์ซ
            if (speed > 25f)
                vel -= v.UpVector * (Downforce * speed * speed * dt);

            // 5) เลี้ยวไว: หมุนทิศทางวิ่งตามพวงมาลัย ตัวรถจะเลี้ยวตามเองอย่างนุ่มนวล
            //    (ไม่สั่งหมุนตัวรถโดยตรง เพื่อไม่ให้รถกระตุก/ยกตัว)
            if (!handbrake && speed > 2f && Math.Abs(steerS) > 0.03f)
            {
                float lowSpd = Clamp(speed / 6f, 0f, 1f);
                float omega = Math.Min(MaxYawDeg * 0.0174533f, MaxLatAccel / Math.Max(speed, 1f));
                float dir = fwdSpeed >= 0f ? 1f : -1f;
                float dRad = -steerS * SteerSign * omega * lowSpd * dir * dt;   // บวก = หมุนซ้าย

                float c = (float)Math.Cos(dRad);
                float s = (float)Math.Sin(dRad);
                vel = new Vector3(vel.X * c - vel.Y * s, vel.X * s + vel.Y * c, vel.Z);
            }

            v.Velocity = vel;
        }
    }
}
