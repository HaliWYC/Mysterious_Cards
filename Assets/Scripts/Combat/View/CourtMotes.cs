using UnityEngine;
using UnityEngine.Rendering;

namespace Mysterious_Cards.Combat
{
    // 两侧的少量环境粒子由地图持有。局部坐标和独立随机种子，不参与命中或对局洗牌。
    internal static class CourtMotes
    {
        public static void Create(Transform parent, Material material, bool bubbles, int side)
        {
            parent.gameObject.SetActive(false);
            var system = parent.gameObject.AddComponent<ParticleSystem>();
            system.useAutoRandomSeed = false;
            system.randomSeed = (uint)(43 + side);

            var main = system.main;
            main.duration = 6;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 6);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, bubbles ? 0.13f : 0.16f);
            main.startSpeed = 0;
            main.maxParticles = 36;
            main.playOnAwake = true;

            var emission = system.emission;
            emission.rateOverTime = 4;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.2f, 0.12f, 7.5f);
            var drift = system.velocityOverLifetime;
            drift.enabled = true;
            drift.x = new ParticleSystem.MinMaxCurve(-0.025f, 0.025f);
            drift.y = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
            drift.z = new ParticleSystem.MinMaxCurve(0.12f, 0.23f);

            var fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.9f, 0.3f),
                    new GradientAlphaKey(0.75f, 0.6f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            var renderer = parent.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            parent.gameObject.SetActive(true);
        }

        // 保留两个粒子系统及其局部粒子。换边时随背景换到另一侧，仍沿画面向上漂。
        public static void Place(Transform parent, BoardGeometry geometry, int side)
        {
            if (geometry.ViewerId == 0)
                side = -side;
            var table = BoardGeometry.Table;
            var point = table.center + new Vector2(side * (table.width / 2 + 42), 44);
            parent.position = geometry.World(point, 0.18f);
            // 沿透视边线分布，避免在近排伸到英雄槽外或切到远排卡面。
            var far = geometry.World(point - Vector2.up * 270, 0.18f);
            parent.rotation = Quaternion.LookRotation(far - parent.position);
        }
    }
}
