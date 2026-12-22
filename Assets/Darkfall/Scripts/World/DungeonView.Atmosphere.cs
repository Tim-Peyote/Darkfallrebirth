using System.Collections.Generic;
using Darkfall.Core;
using UnityEngine;

namespace Darkfall.World
{
    public sealed partial class DungeonView
    {
        private readonly List<Vector2> sources = new List<Vector2>();
        private readonly SpriteRenderer[] drifting = new SpriteRenderer[24];
        private readonly Vector2[] nearest = new Vector2[4];
        private readonly float[] distances = new float[4];
        private float refreshDrift;

        // A fixed pool follows discovered scenery. The source count grows with
        // the floor, but the draw and update budget never grows with it.
        private void AnimateAir(GameManager owner)
        {
            if (owner.IsPaused || sources.Count == 0) return;
            Vector2 hero = owner.Player.transform.position;
            int region = profile.Chapter % 5;
            if (Time.time >= refreshDrift)
            {
                refreshDrift = Time.time + .25f;
                for (int i=0;i<4;i++) distances[i] = 90f;
                foreach (var p in sources)
                {
                    float d = (p-hero).sqrMagnitude;
                    if (d >= distances[3] || !owner.Dungeon.IsExplored((int)p.x,(int)p.y)) continue;
                    int j = 3;
                    while (j>0 && distances[j-1]>d)
                    {
                        nearest[j] = nearest[j-1];
                        distances[j] = distances[j-1];
                        j--;
                    }
                    nearest[j] = p;
                    distances[j] = d;
                }
            }
            for (int i=0; i<drifting.Length; i++)
            {
                int slot = i/6;
                var sprite = drifting[i];
                if (distances[slot] >= 90f)
                {
                    if (sprite != null) sprite.enabled = false;
                    continue;
                }
                if (sprite == null)
                {
                    sprite = drifting[i] = new GameObject("Air").AddComponent<SpriteRenderer>();
                    sprite.transform.SetParent(transform,false);
                    sprite.sprite = RuntimeAssets.Glow;
                    sprite.sharedMaterial = DarkfallRenderMaterials.SpriteUnlit;
                }
                sprite.enabled = true;
                var p = nearest[slot];
                float a = i*2.39f + p.y;
                float age = Mathf.Repeat(Time.time * ((region == 1 ? .57f : .19f)+.037f*(i%4)) + a,1f);
                float phase = age*6.283185f + a;
                float alpha = Mathf.Sin(age*Mathf.PI);
                float width = .029f + .014f*(i%3);
                Color light = SceneArt.Tint(region);
                Vector2 v;
                switch (region)
                {
                    case 0: // Wax dust settling into the stone.
                        v = new Vector2(.66f*Mathf.Cos(phase*.54f),1.85f-age*1.72f);
                        light.a = .51f;
                        break;
                    case 1: // Hot fragments thrown up by the draught.
                        v = new Vector2(.23f*Mathf.Sin(phase)+.48f*age,.46f+1.92f*age);
                        light.g += .4f*(1-age);
                        break;
                    case 2: // Lantern light refracted along the waterline.
                        v = new Vector2(Mathf.Sin(a)*.81f+age*.37f,.09f*Mathf.Cos(phase));
                        width *= 2.4f;
                        light.a = .52f;
                        break;
                    case 3: // Spores drift apart when the player approaches.
                        float spread = 1.07f - Mathf.Clamp01(distances[slot]/8f)*.51f;
                        v = new Vector2(Mathf.Cos(phase)*spread,.58f+.48f*Mathf.Sin(phase*1.6f));
                        light = new Color(.92f,.9f,.38f,.76f);
                        break;
                    default:
                        v = new Vector2(Mathf.Cos(phase)*.91f,.86f+.36f*Mathf.Sin(phase));
                        v = Quaternion.Euler(0,0,(slot%2==0?1:-1)*21)*v;
                        light.b = 1f;
                        break;
                }
                light.a *= alpha * Mathf.Clamp01((90f-distances[slot])/32f);
                sprite.color = light;
                sprite.transform.localScale = new Vector3(width,region==2 ? .043f : width,1f);
                sprite.transform.position = IsoWorld.Project(p)+v+Vector2.up*owner.Dungeon.SurfaceHeight(p);
                sprite.sortingOrder = IsoWorld.SortingOrder(p,1016);
            }
        }
    }
}
