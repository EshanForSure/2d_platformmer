using System;
using UnityEngine;

namespace PenitentCharacter
{
    public class PenitentPowerBar : MonoBehaviour
    {
        public static PenitentPowerBar Instance { get; private set; }

        [Header("Fervour / Power Settings")]
        public float maxPower = 100f;
        public float currentPower = 100f;
        public float ignitionActivationCost = 15f;
        public float ignitionDrainPerSecond = 8f; // Drains over ~10-12 seconds
        public float attackRechargeAmount = 6f;

        [Header("Ignition Status")]
        public bool isIgnited = false;

        public event Action<bool> OnIgnitionStateChanged;
        public event Action<float, float> OnPowerChanged;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            currentPower = maxPower;
        }

        private void Update()
        {
            if (isIgnited)
            {
                currentPower -= ignitionDrainPerSecond * Time.deltaTime;
                if (currentPower <= 0f)
                {
                    currentPower = 0f;
                    SetIgnited(false);
                }
                OnPowerChanged?.Invoke(currentPower, maxPower);
            }
        }

        public bool CanIgnite()
        {
            return currentPower > 5f;
        }

        public bool ToggleIgnition()
        {
            if (isIgnited)
            {
                SetIgnited(false);
                return false;
            }
            else
            {
                if (CanIgnite())
                {
                    currentPower = Mathf.Max(0f, currentPower - ignitionActivationCost);
                    SetIgnited(true);
                    return true;
                }
                return false;
            }
        }

        public void SetIgnited(bool ignited)
        {
            if (isIgnited == ignited) return;
            isIgnited = ignited;
            OnIgnitionStateChanged?.Invoke(isIgnited);
            OnPowerChanged?.Invoke(currentPower, maxPower);
        }

        public void AddPower(float amount)
        {
            currentPower = Mathf.Clamp(currentPower + amount, 0f, maxPower);
            OnPowerChanged?.Invoke(currentPower, maxPower);
        }
    }
}
