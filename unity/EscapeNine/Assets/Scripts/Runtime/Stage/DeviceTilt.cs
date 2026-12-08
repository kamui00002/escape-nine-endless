// DeviceTilt.cs
// 端末の傾き (Input.acceleration) を、盤面を覗き込むカメラの角度 (ヨー / ピッチ、度) に変える計算。
// CameraRig から切り出した (実機でしか動かない演出なので、EditMode テストで動きを確かめるため)。
//
// 「まっすぐ」の基準は、今の持ち方へゆっくり追いつく (RecenterSeconds)。
// 2026-12-08 まで基準は盤面の表示開始時に 1 回だけ取り込んでいたため、その瞬間に端末が傾いていたときや
// 途中で持ち方を変えたときに、その差のぶん盤面がずっと斜めのままになった (持ち主が build 27 の実機で報告)。
// さっと傾けたときは覗き込め、同じ傾きで持ち続けると数秒で正面に戻る。

using UnityEngine;

namespace EscapeNine.Runtime.Stage
{
    public sealed class DeviceTilt
    {
        // 2026-07-06 ±6°→±16°→±24°→±34°。2026-07-07 第5版: 重ねての「もっと派手に」で、ヨーを更に上げると
        // マスが画面端で切れるため、代わりに前後傾き(ピッチ)を足して2軸化=「箱を覗き込む」立体感を増強。
        public const float MaxYawDegrees = 38f;    // 左右傾きで盤面中心まわりに最大 ±38° ヨー
        public const float MaxPitchDegrees = 18f;  // 前後傾きで盤面中心まわりに最大 ±18° ピッチ (上下の覗き込み)
        private const float PitchGain = 1.5f;      // accel.z の変化に対するピッチ感度 (基準からの差分に乗算)
        private const float Smoothing = 9f;        // 目標へ寄せる速さ (大=機敏 / 小=ゆったり)。フレームレート非依存
        // 2026-07-09 オーナー「揺れが斜めで気持ち悪い」→ 優勢軸ブレンド。ヨーとピッチが同時に効くと合成が
        // 斜めになるため、片軸が優勢な時はもう片方を最大 AxisDominance ぶん減衰させ、水平 or 垂直へ寄せる
        // (両軸が同程度=意図的な斜めの時だけ両方効く)。0=無効(常に両軸) / 1=弱い方を完全に殺す。
        private const float AxisDominance = 0.8f;

        /// <summary>基準が今の持ち方に追いつく時定数 (秒)。この 3 倍ほどの時間で、ほぼ正面に戻る。</summary>
        public const float RecenterSeconds = 2f;

        private float _yawBaseline;
        private float _pitchBaseline;
        private bool _calibrated;

        /// <summary>平滑化した現在のヨー角 (度)。</summary>
        public float Yaw { get; private set; }

        /// <summary>平滑化した現在のピッチ角 (度)。</summary>
        public float Pitch { get; private set; }

        /// <summary>正面に戻し、次の Step の持ち方を新しい基準にする。</summary>
        public void Reset()
        {
            _calibrated = false;
            Yaw = 0f;
            Pitch = 0f;
        }

        /// <summary>1 フレーム分進める。accel = Input.acceleration (重力込み、単位 G)。</summary>
        public void Step(Vector3 accel, float deltaTime)
        {
            if (!_calibrated)
            {
                // センサーの値がまだ来ていない間は全部 0 (実機では重力があるので 0 にならない)。
                // これを基準にすると、値が来た瞬間に大きく傾く。エディタは常に 0 なので無反応のまま。
                if (accel == Vector3.zero) return;
                _yawBaseline = accel.x;
                _pitchBaseline = accel.z;
                _calibrated = true;
            }

            float follow = 1f - Mathf.Exp(-deltaTime / RecenterSeconds);
            _yawBaseline = Mathf.Lerp(_yawBaseline, accel.x, follow);
            _pitchBaseline = Mathf.Lerp(_pitchBaseline, accel.z, follow);

            // 基準からの差を正規化 (-1..1) してから優勢軸ブレンド。片軸が優勢な時にもう片方を減衰させ、
            // ヨー+ピッチの同時発火で生じる「斜め揺れ」を抑えて水平 or 垂直へ寄せる。符号は「傾けた側から覗く」感。
            float rawYaw = Mathf.Clamp(-(accel.x - _yawBaseline), -1f, 1f);
            float rawPitch = Mathf.Clamp((accel.z - _pitchBaseline) * PitchGain, -1f, 1f);
            float yawMag = Mathf.Abs(rawYaw);
            float pitchMag = Mathf.Abs(rawPitch);
            rawYaw *= 1f - AxisDominance * Mathf.Clamp01(pitchMag - yawMag);   // ピッチ優勢時はヨーをフェード
            rawPitch *= 1f - AxisDominance * Mathf.Clamp01(yawMag - pitchMag); // ヨー優勢時はピッチをフェード

            float smooth = 1f - Mathf.Exp(-Smoothing * deltaTime);
            Yaw = Mathf.Lerp(Yaw, rawYaw * MaxYawDegrees, smooth);
            Pitch = Mathf.Lerp(Pitch, rawPitch * MaxPitchDegrees, smooth);
        }
    }
}
