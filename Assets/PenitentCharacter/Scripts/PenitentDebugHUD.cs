using UnityEngine;

namespace PenitentCharacter
{
    public class PenitentDebugHUD : MonoBehaviour
    {
        private PenitentMotor motor;
        private PenitentStateMachine sm;
        private PenitentPowerBar powerBar;
        private Rigidbody2D rb;

        private void Start()
        {
            motor = GetComponent<PenitentMotor>();
            sm = GetComponent<PenitentStateMachine>();
            powerBar = GetComponent<PenitentPowerBar>();
            rb = GetComponent<Rigidbody2D>();
        }

        private void OnGUI()
        {
            if (motor == null || sm == null || rb == null) return;

            GUIStyle boxStyle = new GUIStyle(GUI.skin.box);
            boxStyle.fontSize = 14;
            boxStyle.alignment = TextAnchor.UpperLeft;
            boxStyle.normal.textColor = Color.white;

            // Diagnostic Info Window
            GUILayout.BeginArea(new Rect(15, 15, 380, 270), boxStyle);
            GUILayout.Label("<b>=== PENITENT ONE CONTROLLER ===</b>");
            GUILayout.Label($"<b>Weapon:</b> <color=cyan>{sm.CurrentWeapon}</color> (Press X to switch)");
            
            bool ignited = powerBar != null && powerBar.isIgnited;
            string flameStatus = ignited 
                ? "<color=#ff5500><b>IGNITED (BURNING)</b></color>" 
                : "<color=#aaaaaa>NORMAL</color>";
            GUILayout.Label($"<b>Fire Flame Status:</b> {flameStatus} (Press Q to toggle)");

            GUILayout.Label($"<b>State:</b> <color=yellow>{sm.CurrentState}</color>");
            GUILayout.Label($"<b>Grounded:</b> {(motor.IsGrounded ? "<color=green>YES</color>" : "<color=red>NO</color>")}");
            GUILayout.Label($"<b>Velocity:</b> X={rb.linearVelocity.x:F2}, Y={rb.linearVelocity.y:F2}");
            GUILayout.Label($"<b>Jump Height:</b> {motor.jumpHeight} units (Snappy Air Control)");
            GUILayout.Space(6);
            GUILayout.Label("<b>Controls:</b>");
            GUILayout.Label("<b>Q: Ignite / Extinguish Weapon Fire (Drains Power)</b>");
            GUILayout.Label("A / D: Run | Space: Jump (No Air Drift)");
            GUILayout.Label("Shift: Dodge Slide | J / LMB: Heavy / Light Attack");
            GUILayout.Label("K / RMB: Parry (Mea Culpa) | X: Switch Weapon");
            GUILayout.EndArea();

            // Custom On-Screen Power Bar (Fervour Gauge)
            DrawPowerBarUI();
        }

        private void DrawPowerBarUI()
        {
            if (powerBar == null) return;

            float barWidth = 260f;
            float barHeight = 22f;
            float xPos = 15f;
            float yPos = Screen.height - 45f;

            // Background Bar
            Rect bgRect = new Rect(xPos, yPos, barWidth, barHeight);
            GUI.color = new Color(0.12f, 0.12f, 0.14f, 0.9f);
            GUI.DrawTexture(bgRect, Texture2D.whiteTexture);

            // Fill Bar
            float fillRatio = Mathf.Clamp01(powerBar.currentPower / powerBar.maxPower);
            Rect fillRect = new Rect(xPos + 2, yPos + 2, (barWidth - 4) * fillRatio, barHeight - 4);

            // Dynamic color: Fiery Orange when ignited, Mystic Gold/Cyan when normal
            Color barColor = powerBar.isIgnited 
                ? new Color(1.0f, 0.35f, 0.05f, 0.95f) 
                : new Color(0.85f, 0.70f, 0.20f, 0.95f);
            GUI.color = barColor;
            GUI.DrawTexture(fillRect, Texture2D.whiteTexture);

            // Border
            GUI.color = new Color(0.4f, 0.35f, 0.25f, 1f);
            GUI.Box(bgRect, GUIContent.none);

            // Text Label
            GUI.color = Color.white;
            GUIStyle textStyle = new GUIStyle(GUI.skin.label);
            textStyle.fontSize = 12;
            textStyle.fontStyle = FontStyle.Bold;
            textStyle.alignment = TextAnchor.MiddleCenter;
            string powerText = powerBar.isIgnited 
                ? $"FERVOUR: {powerBar.currentPower:F0} / {powerBar.maxPower:F0} (DRAINING)" 
                : $"FERVOUR: {powerBar.currentPower:F0} / {powerBar.maxPower:F0}";
            GUI.Label(bgRect, powerText, textStyle);
        }
    }
}
