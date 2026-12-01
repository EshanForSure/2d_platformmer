using UnityEngine;

namespace PenitentCharacter
{
    [RequireComponent(typeof(SpriteRenderer))]
    public class PenitentFireOverlay : MonoBehaviour
    {
        private SpriteRenderer spriteRenderer;
        private PenitentAnimationCatalog catalog;
        private PenitentPowerBar powerBar;
        private PenitentAnimationPlayer baseAnimPlayer;

        public string CurrentOverlayName { get; private set; } = "";
        public int CurrentFrameIndex { get; private set; } = 0;
        private PenitentAnimationData currentAnim;

        private void Awake()
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
            catalog = GetComponentInParent<PenitentAnimationCatalog>();
            powerBar = GetComponentInParent<PenitentPowerBar>();
            baseAnimPlayer = transform.parent != null ? transform.parent.GetComponentInChildren<PenitentAnimationPlayer>() : null;
            if (baseAnimPlayer == null) baseAnimPlayer = FindFirstObjectByType<PenitentAnimationPlayer>();

            // Blend mode: Additive or Sprites/Default with fiery vibrant tint
            spriteRenderer.material = new Material(Shader.Find("Sprites/Default"));
            spriteRenderer.color = new Color(1.0f, 0.9f, 0.7f, 0.95f);
            spriteRenderer.sortingOrder = 2; // Render directly in front of Penitent base sprite
            spriteRenderer.enabled = false;
        }

        private void OnEnable()
        {
            if (baseAnimPlayer != null)
            {
                baseAnimPlayer.OnFrameChanged += OnBaseFrameChanged;
            }
            if (powerBar != null)
            {
                powerBar.OnIgnitionStateChanged += OnIgnitionChanged;
            }
        }

        private void OnDisable()
        {
            if (baseAnimPlayer != null)
            {
                baseAnimPlayer.OnFrameChanged -= OnBaseFrameChanged;
            }
            if (powerBar != null)
            {
                powerBar.OnIgnitionStateChanged -= OnIgnitionChanged;
            }
        }

        private void OnIgnitionChanged(bool ignited)
        {
            if (!ignited)
            {
                spriteRenderer.enabled = false;
                spriteRenderer.sprite = null;
                currentAnim = null;
                CurrentOverlayName = "";
            }
            else
            {
                spriteRenderer.enabled = true;
            }
        }

        public void PlayOverlay(string overlayName)
        {
            if (catalog == null) catalog = GetComponentInParent<PenitentAnimationCatalog>();
            if (catalog == null) catalog = FindFirstObjectByType<PenitentAnimationCatalog>();
            if (catalog == null) return;

            if (CurrentOverlayName == overlayName && currentAnim != null) return;

            currentAnim = catalog.GetAnimation(overlayName);
            CurrentOverlayName = overlayName;
            CurrentFrameIndex = 0;

            if (currentAnim != null && currentAnim.sprites.Count > 0)
            {
                spriteRenderer.enabled = true;
                spriteRenderer.sprite = currentAnim.sprites[0];
            }
            else
            {
                spriteRenderer.enabled = false;
                spriteRenderer.sprite = null;
            }
        }

        public void StopOverlay()
        {
            spriteRenderer.enabled = false;
            spriteRenderer.sprite = null;
            currentAnim = null;
            CurrentOverlayName = "";
        }

        private void OnBaseFrameChanged(string animName, int frameIndex)
        {
            if (powerBar != null && !powerBar.isIgnited && animName != "Heavy_Ignition" && animName != "Heavy_AirIgnition")
            {
                if (spriteRenderer.enabled) StopOverlay();
                return;
            }

            // Map base animation to continuous fire VFX overlay
            string targetOverlay = null;
            if (animName == "Heavy_Ignition" || animName == "Heavy_AirIgnition")
            {
                targetOverlay = "Fire_IgnitionBurst";
            }
            else if (animName == "Heavy_Idle")
            {
                targetOverlay = "Fire_Idle";
            }
            else if (animName == "Heavy_Run")
            {
                targetOverlay = "Fire_Run";
            }
            else if (animName == "Heavy_Jump")
            {
                targetOverlay = "Fire_Jump";
            }
            else if (animName == "Heavy_JumpHorizontal")
            {
                targetOverlay = "Fire_JumpHorizontal";
            }
            else if (animName == "Heavy_Attack")
            {
                targetOverlay = "Fire_Attack";
            }
            else if (animName == "Heavy_JumpAttack")
            {
                targetOverlay = "Fire_JumpAttack";
            }

            if (!string.IsNullOrEmpty(targetOverlay))
            {
                PlayOverlay(targetOverlay);
                if (currentAnim != null && currentAnim.sprites.Count > 0)
                {
                    int clampedIdx = Mathf.Clamp(frameIndex, 0, currentAnim.sprites.Count - 1);
                    spriteRenderer.sprite = currentAnim.sprites[clampedIdx];
                    spriteRenderer.enabled = true;
                }
            }
            else
            {
                StopOverlay();
            }
        }

        public void SetFacing(bool faceRight)
        {
            transform.localScale = new Vector3(faceRight ? 1f : -1f, 1f, 1f);
        }
    }
}
