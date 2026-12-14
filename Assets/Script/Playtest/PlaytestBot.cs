using System.Collections.Generic;
using UnityEngine;

public enum BotPersona
{
    Aggressive = 0,   // lao vào gần, bắn nhiều
    Kiter = 1,        // giữ khoảng cách, vừa lùi vừa bắn, hay dash
    Camper = 2,       // đứng gần giữa map, chỉ né khi bị áp sát / vùng đỏ
    Noob = 3          // phản xạ chậm, ngắm lệch, không dash
}

/// Bot chơi thử. Được PlaytestRunner gắn vào Player, điều khiển qua hook
/// BotMove / BotAimPoint / BotDash (PlayerMovement) và BotFire (PlayerShoot).
public class PlaytestBot : MonoBehaviour
{
    private enum Kind { Normal, Strong, Charger, Exploder, Shooter, Boss }

    private struct Foe
    {
        public Transform t;
        public Rigidbody2D rb;
        public HealthController hp;
        public Kind kind;
    }

    private struct Pickup
    {
        public Transform t;
        public int type;   // 0 = đạn, 1 = máu, 2 = món có ích khác (súng, nâng cấp, khiên...)
    }

    public BotPersona Persona { get; private set; }

    private PlayerMovement _move;
    private PlayerShoot _shoot;
    private HealthController _health;

    private readonly List<Foe> _foes = new List<Foe>();
    private readonly List<Pickup> _pickups = new List<Pickup>();

    private float _nextThink;
    private Vector2 _moveDir;
    private float _noiseAngle;
    private float _nextNoise;
    private Vector2 _lastAimDir = Vector2.up;

    // Tham số theo persona
    private float _thinkInterval;
    private float _preferredDist;
    private float _crowdDist;
    private float _fireRange;
    private float _aimNoise;
    private float _fireAngle;
    private float _ammoWant;
    private float _hpWant;
    private float _pickupRadius;
    private bool _canDash;
    private bool _stationary;

    private const float BulletSpeed = 12f;

    public void Init(BotPersona persona, PlayerMovement move, PlayerShoot shoot, HealthController health)
    {
        Persona = persona;
        _move = move;
        _shoot = shoot;
        _health = health;

        switch (persona)
        {
            case BotPersona.Aggressive:
                _thinkInterval = 0.1f; _preferredDist = 3f; _crowdDist = 1.6f; _fireRange = 9f;
                _aimNoise = 3f; _fireAngle = 10f; _ammoWant = 0.5f; _hpWant = 0.6f;
                _pickupRadius = 10f; _canDash = true; _stationary = false;
                break;
            case BotPersona.Kiter:
                _thinkInterval = 0.1f; _preferredDist = 6.5f; _crowdDist = 2.5f; _fireRange = 10f;
                _aimNoise = 3f; _fireAngle = 10f; _ammoWant = 0.7f; _hpWant = 0.7f;
                _pickupRadius = 13f; _canDash = true; _stationary = false;
                break;
            case BotPersona.Camper:
                _thinkInterval = 0.1f; _preferredDist = 0f; _crowdDist = 2f; _fireRange = 10f;
                _aimNoise = 4f; _fireAngle = 10f; _ammoWant = 1.1f; _hpWant = 1.1f;
                _pickupRadius = 3.5f; _canDash = false; _stationary = true;
                break;
            default: // Noob
                _thinkInterval = 0.45f; _preferredDist = 4f; _crowdDist = 1.2f; _fireRange = 8f;
                _aimNoise = 14f; _fireAngle = 22f; _ammoWant = 0.3f; _hpWant = 0.4f;
                _pickupRadius = 8f; _canDash = false; _stationary = false;
                break;
        }

        _move.BotControlled = true;
        _move.BotMove = Vector2.zero;
        _move.BotAimPoint = (Vector2)transform.position + (Vector2)transform.up * 5f;
        _shoot.BotFire = false;
    }

    private void OnDestroy()
    {
        if (_move != null) { _move.BotControlled = false; _move.BotMove = Vector2.zero; }
        if (_shoot != null) { _shoot.BotFire = false; }
    }

    private void Update()
    {
        if (_move == null || _shoot == null || _health == null) return;

        if (GameManager.IsGameOver)
        {
            _move.BotMove = Vector2.zero;
            _shoot.BotFire = false;
            return;
        }

        if (Time.time >= _nextThink)
        {
            _nextThink = Time.time + _thinkInterval;
            Refresh();
            Think();
        }

        Aim();
    }

    // ------------------------------------------------------------ Cảm biến

    private static Kind Classify(string objectName)
    {
        string n = objectName.ToLowerInvariant();
        if (n.Contains("boss")) return Kind.Boss;
        if (n.Contains("strong")) return Kind.Strong;
        if (n.Contains("charger")) return Kind.Charger;
        if (n.Contains("exploder")) return Kind.Exploder;
        if (n.Contains("shooter")) return Kind.Shooter;
        return Kind.Normal;
    }

    private static float Weight(Kind k)
    {
        switch (k)
        {
            case Kind.Boss: return 3f;
            case Kind.Exploder: return 2.5f;
            case Kind.Strong: return 2f;
            case Kind.Charger: return 1.5f;
            case Kind.Shooter: return 0.6f;
            default: return 1f;
        }
    }

    private void Refresh()
    {
        _foes.Clear();
        EnemyWaveMember[] members = FindObjectsByType<EnemyWaveMember>(FindObjectsSortMode.None);
        for (int i = 0; i < members.Length; i++)
        {
            EnemyWaveMember m = members[i];
            if (m == null) continue;

            HealthController hp = m.GetComponent<HealthController>();
            if (hp == null || hp.RemainingHealthPercentage <= 0f) continue;

            Foe f;
            f.t = m.transform;
            f.rb = m.GetComponent<Rigidbody2D>();
            f.hp = hp;
            f.kind = Classify(m.name);
            _foes.Add(f);
        }

        _pickups.Clear();
        Collectable[] collectables = FindObjectsByType<Collectable>(FindObjectsSortMode.None);
        for (int i = 0; i < collectables.Length; i++)
        {
            Collectable c = collectables[i];
            if (c == null) continue;

            // Bỏ qua coin: nhặt coin sẽ ghi vào PlayerProfile thật.
            if (c.GetComponent<CoinCollectableBehaviour>() != null) continue;

            Pickup p;
            p.t = c.transform;
            if (c.GetComponent<AmmoCollectableBehaviour>() != null) p.type = 0;
            else if (c.GetComponent<HealthCollectableBehaviour>() != null) p.type = 1;
            else p.type = 2;
            _pickups.Add(p);
        }
    }

    // ------------------------------------------------------------ Di chuyển

    private void Think()
    {
        Vector2 pos = transform.position;

        float ammoFrac = _shoot.MaxAmmo > 0 ? (float)_shoot.CurrentAmmo / _shoot.MaxAmmo : 1f;
        float hpFrac = _health.RemainingHealthPercentage;

        // Chọn món muốn nhặt (gần nhất trong số món cần)
        Transform wanted = null;
        float wantedDist = float.MaxValue;
        for (int i = 0; i < _pickups.Count; i++)
        {
            Pickup pk = _pickups[i];
            if (pk.t == null) continue;

            float d = Vector2.Distance(pos, pk.t.position);
            if (d > _pickupRadius) continue;

            bool want = pk.type == 0 ? ammoFrac < _ammoWant
                      : pk.type == 1 ? hpFrac < _hpWant
                      : true;
            if (!want) continue;

            if (d < wantedDist) { wantedDist = d; wanted = pk.t; }
        }

        float urgency = (ammoFrac < 0.2f || hpFrac < 0.3f) ? 2.5f : 1.2f;

        Vector2 bestDir = Vector2.zero;
        float best = float.NegativeInfinity;

        for (int i = -1; i < 16; i++)
        {
            Vector2 dir = i < 0
                ? Vector2.zero
                : new Vector2(Mathf.Cos(i * Mathf.PI / 8f), Mathf.Sin(i * Mathf.PI / 8f));

            float s = Score(pos, dir, wanted, urgency);
            if (s > best) { best = s; bestDir = dir; }
        }

        _moveDir = bestDir;
        _move.BotMove = bestDir;

        TryDash(pos, bestDir);
    }

    private float Score(Vector2 pos, Vector2 dir, Transform pickup, float urgency)
    {
        Vector2 p1 = pos + dir * 1.6f;
        Vector2 p2 = pos + dir * 3.6f;
        float s = 0f;

        // Vùng nguy hiểm (đang cảnh báo hoặc đang gây sát thương)
        if (HazardZoneManager.IsInHazard(p1, 0.5f)) s -= 100f;
        if (HazardZoneManager.IsInHazard(p2, 0.5f)) s -= 40f;

        // Mép arena
        ArenaBounds arena = ArenaBounds.Instance;
        Vector2 center = Vector2.zero;
        if (arena != null)
        {
            center = (arena.Min + arena.Max) * 0.5f;
            float m = Mathf.Min(
                Mathf.Min(p1.x - arena.Min.x, arena.Max.x - p1.x),
                Mathf.Min(p1.y - arena.Min.y, arena.Max.y - p1.y));
            if (m < 2.5f) s -= (2.5f - m) * 5f;
            if (m < 0.8f) s -= 20f;
        }

        // Quái
        float nearest = float.MaxValue;
        for (int i = 0; i < _foes.Count; i++)
        {
            Foe f = _foes[i];
            if (f.t == null) continue;

            float d = Vector2.Distance(p1, f.t.position);
            float safe = _crowdDist;
            if (f.kind == Kind.Exploder) safe *= 1.8f;
            else if (f.kind == Kind.Boss) safe *= 1.6f;

            if (d < safe) s -= (safe - d) * 4f * Weight(f.kind);
            if (d < nearest) nearest = d;
        }

        if (!_stationary && _preferredDist > 0f && nearest < float.MaxValue)
        {
            s -= Mathf.Abs(nearest - _preferredDist) * 0.9f;
        }

        // Món muốn nhặt
        if (pickup != null)
        {
            s -= Vector2.Distance(p1, pickup.position) * urgency;
        }

        // Kéo nhẹ về giữa map để khỏi dính mép; camper đứng yên là chính
        s -= Vector2.Distance(p1, center) * (_stationary ? 0.15f : 0.08f);
        if (_stationary && dir == Vector2.zero) s += 6f;

        // Quán tính, tránh rung lắc đổi hướng liên tục
        s += Vector2.Dot(dir, _moveDir) * 0.6f;

        return s;
    }

    private void TryDash(Vector2 pos, Vector2 chosenDir)
    {
        if (!_canDash || _move.IsDashing || _move.DashReadyProgress < 1f) return;

        float nearest = float.MaxValue;
        Vector2 nearestPos = pos;
        for (int i = 0; i < _foes.Count; i++)
        {
            if (_foes[i].t == null) continue;
            Vector2 fp = _foes[i].t.position;
            float d = Vector2.Distance(pos, fp);
            if (d < nearest) { nearest = d; nearestPos = fp; }
        }

        bool inHazard = HazardZoneManager.IsInHazard(pos, 0.4f);
        if (nearest > 1.3f && !inHazard) return;

        Vector2 dashDir = chosenDir;
        if (dashDir.sqrMagnitude < 0.01f)
        {
            dashDir = pos - nearestPos;
            if (dashDir.sqrMagnitude < 0.0001f) dashDir = Vector2.up;
            dashDir.Normalize();
        }

        _move.BotMove = dashDir;
        _move.BotDash();
        _move.BotMove = chosenDir;
    }

    // ------------------------------------------------------------ Ngắm và bắn

    private void Aim()
    {
        Vector2 pos = transform.position;

        Transform target = null;
        Rigidbody2D targetBody = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < _foes.Count; i++)
        {
            Foe f = _foes[i];
            if (f.t == null) continue;

            float d = Vector2.Distance(pos, f.t.position);
            if (d > _fireRange) continue;

            // Ưu tiên exploder (diệt trước khi nó tới) và shooter
            float sc = d;
            if (f.kind == Kind.Exploder) sc -= 3f;
            else if (f.kind == Kind.Shooter) sc -= 1.5f;

            if (sc < bestScore)
            {
                bestScore = sc;
                target = f.t;
                targetBody = f.rb;
            }
        }

        if (target == null)
        {
            _shoot.BotFire = false;
            _move.BotAimPoint = pos + _lastAimDir * 5f;
            return;
        }

        Vector2 tp = target.position;
        float dist = Vector2.Distance(pos, tp);
        if (targetBody != null)
        {
            tp += targetBody.linearVelocity * (dist / BulletSpeed);
        }

        Vector2 dir = tp - pos;
        if (dir.sqrMagnitude < 0.0001f) dir = _lastAimDir;
        dir.Normalize();

        if (Time.time >= _nextNoise)
        {
            _nextNoise = Time.time + 0.3f;
            _noiseAngle = Random.Range(-_aimNoise, _aimNoise);
        }

        Vector3 rotated = Quaternion.Euler(0f, 0f, _noiseAngle) * new Vector3(dir.x, dir.y, 0f);
        dir = new Vector2(rotated.x, rotated.y);

        _lastAimDir = dir;
        _move.BotAimPoint = pos + dir * 8f;

        float angleError = Vector2.Angle(transform.up, dir);
        _shoot.BotFire = _shoot.HasAmmo && angleError < _fireAngle;
    }
}
