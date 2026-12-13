using UnityEngine;

public enum WeaponType { None, Sword, Greatsword, Axe, Claws, Staff, Daggers }
public enum AttackStyle { Melee, Ranged }

/// Описание юнита: статы + внешний вид. Используется игроком, врагами, боссами и тенями.
/// Ассеты лежат в Resources/Units (их настраивает Сержан).
[CreateAssetMenu(menuName = "ShadowMonarch/Unit Definition", fileName = "Unit_")]
public class UnitDef : ScriptableObject
{
    [Header("Stats")]
    public string displayName = "Enemy";
    public float maxHealth = 60f, damage = 10f, moveSpeed = 3.5f;
    public float attackRange = 1.8f, attackCooldown = 1.4f, aggroRange = 40f;
    public AttackStyle style = AttackStyle.Melee;

    [Header("Patrol (пока не заметил игрока)")]
    [Tooltip("Радиус прогулки вокруг точки появления; 0 — стоит на месте")]
    public float patrolRadius = 5f;
    [Tooltip("Скорость патруля как доля moveSpeed")]
    public float patrolSpeed = 0.45f;
    [Tooltip("Пауза в каждой точке патруля, секунды")]
    public float patrolPause = 1.5f;
    [Tooltip("Заметив игрока или получив урон, будит союзников в этом радиусе")]
    public float alertRadius = 9f;

    [Header("Ranged")]
    [Tooltip("Стрелок отступает, если игрок ближе этой дистанции; 0 — не отступает")]
    public float retreatRange = 0f;
    [Tooltip("Сколько секунд подряд можно отступать, потом нужно атаковать")]
    public float retreatTime = 1.2f;

    [Header("Boss")]
    public bool isBoss;
    public bool canSlam, canCharge, canSummon;
    [Tooltip("Маг-босс: веер огненных шаров, метеоры, телепорт от игрока")]
    public bool canVolley, canMeteor, canBlink;
    public UnitDef minion;

    [Header("Look")]
    public float scale = 1f, bulk = 1f;
    public Color bodyColor = new(0.3f, 0.3f, 0.32f);
    public Color armorColor = new(0.15f, 0.15f, 0.17f);
    public Color glowColor = new(1f, 0.2f, 0.1f);
    public WeaponType weapon = WeaponType.Sword;
    public bool horns, helmet, cape, pads, wings, coat, hair;
    [Tooltip("Облик орка-шамана: клыки, головной убор из перьев, мантия, ожерелье из костей")]
    public bool orc;
    public Color accentColor = new(0.75f, 0.2f, 0.15f);
}
