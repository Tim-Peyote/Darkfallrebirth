using Darkfall.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Darkfall.UI
{
    [RequireComponent(typeof(Image))]
    public sealed class UIHeroIdleAnimator : MonoBehaviour
    {
        private Image image;
        private string sheet;
        private float phase;

        public void Initialize(HeroClass heroClass, float timeOffset)
        {
            image = GetComponent<Image>();
            sheet = heroClass == HeroClass.Mage ? "mage-v2" :
                heroClass == HeroClass.Warrior ? "warrior-v2" : "rogue-v2";
            phase = timeOffset + .38f;
            Update();
        }

        private void Update()
        {
            if (image == null) return;
            var pose = DirectionalSpriteAtlas.Get(sheet, Vector2.down, CharacterMotion.Idle,
                Time.unscaledTime + phase);
            if (pose == null || image.sprite == pose) return;
            image.sprite = pose;
            var rect = image.rectTransform;
            rect.sizeDelta = (Vector2)pose.bounds.size * 284f;
            rect.pivot = pose.pivot / pose.rect.size;
            rect.anchoredPosition = new Vector2(0, -117);
        }
    }
}
