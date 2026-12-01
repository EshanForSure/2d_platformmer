/// <summary>Things the player does that other systems (sound, behaviour recorder) want to react to.</summary>
public enum PlayerAction
{
    Jump,
    Land,          // value = fall speed just before touching down
    Dash,
    Slash,
    Overhead,
    AirAttack,
    Teleport,
    Damage,
    Death,
    HitBoss,
    HitDecoration,
    Parry,         // the parry swing started
    ParryHit,      // a blow was parried, value = the damage it would have done
    Ignite,        // Q: ignite mode switched on
    Extinguish     // ignite mode switched off (Q, or the power ran out)
}
