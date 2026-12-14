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
        public bool los;   // không bị tường chắn giữa bot và quái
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

    // ---- Tường / vật cản + tìm đường ----
    private const float Cell = 0.5f;
    private const float WalkRadius = 0.42f;   // collider người chơi bán kính 0.45
    private int _wallMask;
    private bool[] _walk;
    private bool[] _solid;     // tâm ô nằm trong tường (hoặc sát tường): không được đi xuyên qua khi tìm ô gần nhất
    private int[] _visit;
    private int _stamp;
    private int[] _snapQueue;
    private int[] _dist;
    private int[] _parent;
    private int[] _queue;
    private int _gw, _gh;
    private Vector2 _gmin;
    private float _nextGridBuild;
    private bool _hasBfs;

    private float _lastEngage;            // lần cuối có quái trong tầm bắn và không bị chắn
    private Vector2 _stuckRefPos;
    private float _stuckRefTime;
    private float _unstickUntil;
    private Vector2 _unstickDir;

    private static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
    private static readonly int[] Dy = { 0, 0, 1, -1, 1, -1, 1, -1 };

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

        _wallMask = LayerMask.GetMask("Wall");
        _lastEngage = Time.time;
        _stuckRefPos = transform.position;
        _stuckRefTime = Time.time;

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
        Vector2 myPos = transform.position;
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
            f.los = _wallMask == 0 ||
                    Physics2D.Linecast(myPos, (Vector2)m.transform.position, _wallMask).collider == null;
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

        // --- Thoát kẹt: muốn đi mà không nhúc nhích được thì đổi hướng ngẫu nhiên một lúc ---
        if (Time.time >= _stuckRefTime + 1.2f)
        {
            bool wantedMove = _moveDir != Vector2.zero;
            if (wantedMove && !_move.IsDashing && Vector2.Distance(pos, _stuckRefPos) < 0.35f)
            {
                _unstickDir = PickFreeDirection(pos);
                _unstickUntil = Time.time + 0.8f;
            }
            _stuckRefPos = pos;
            _stuckRefTime = Time.time;
        }

        if (Time.time < _unstickUntil)
        {
            _moveDir = _unstickDir;
            _move.BotMove = _unstickDir;
            return;
        }

        // --- Lưới đi được (dựng lại mỗi ~1s vì thùng nổ có thể bị phá / sinh thêm) ---
        if (Time.time >= _nextGridBuild)
        {
            BuildGrid();
            _nextGridBuild = Time.time + 1f;
        }

        _hasBfs = Bfs(pos);

        float ammoFrac = _shoot.MaxAmmo > 0 ? (float)_shoot.CurrentAmmo / _shoot.MaxAmmo : 1f;
        float hpFrac = _health.RemainingHealthPercentage;

        // --- Chọn món muốn nhặt (gần nhất theo đường đi trong số món cần) ---
        Transform wanted = null;
        float wantedDist = float.MaxValue;
        int wantedCell = -1;
        for (int i = 0; i < _pickups.Count; i++)
        {
            Pickup pk = _pickups[i];
            if (pk.t == null) continue;

            float straight = Vector2.Distance(pos, pk.t.position);
            if (straight > _pickupRadius) continue;

            bool want = pk.type == 0 ? ammoFrac < _ammoWant
                      : pk.type == 1 ? hpFrac < _hpWant
                      : true;
            if (!want) continue;

            int cell = -1;
            float d = _hasBfs ? PathDist(pk.t.position, out cell) : straight;
            if (!_hasBfs) cell = -1;
            if (d >= float.MaxValue) continue;   // không có đường tới

            if (d < wantedDist) { wantedDist = d; wanted = pk.t; wantedCell = cell; }
        }

        float urgency = (ammoFrac < 0.2f || hpFrac < 0.3f) ? 2.5f : 1.2f;

        // --- Mục tiêu di chuyển theo đường đi: món nhặt, hoặc đi săn quái ---
        Vector2 goalDir = Vector2.zero;
        float goalWeight = 0f;

        if (wanted != null)
        {
            goalDir = _hasBfs && wantedCell >= 0
                ? DirFromCell(wantedCell, pos)
                : ((Vector2)wanted.position - pos).normalized;
            goalWeight = urgency * 4f;
        }
        else if (_foes.Count > 0)
        {
            bool hunting = Time.time - _lastEngage > 5f;   // lâu rồi không có quái nào bắn được -> đi tìm
            int bestFoe = -1;
            int bestCell = -1;
            float bestPath = float.MaxValue;

            for (int i = 0; i < _foes.Count; i++)
            {
                if (_foes[i].t == null) continue;
                int cell = -1;
                float d = _hasBfs
                    ? PathDist(_foes[i].t.position, out cell)
                    : Vector2.Distance(pos, _foes[i].t.position);
                if (!_hasBfs) cell = -1;
                if (d < bestPath) { bestPath = d; bestFoe = i; bestCell = cell; }
            }

            if (bestFoe >= 0)
            {
                bool far = bestPath > _preferredDist + 2.5f;
                bool approach = hunting || (!_stationary && (!_foes[bestFoe].los || far));

                if (approach)
                {
                    goalDir = _hasBfs && bestCell >= 0
                        ? DirFromCell(bestCell, pos)
                        : ((Vector2)_foes[bestFoe].t.position - pos).normalized;
                    goalWeight = hunting ? 4f : 3f;
                }
            }

            _isHunting = hunting;
        }

        // --- Chấm điểm 16 hướng + đứng yên ---
        Vector2 bestDir = Vector2.zero;
        float best = float.NegativeInfinity;

        for (int i = -1; i < 16; i++)
        {
            Vector2 dir = i < 0
                ? Vector2.zero
                : new Vector2(Mathf.Cos(i * Mathf.PI / 8f), Mathf.Sin(i * Mathf.PI / 8f));

            float sc = Score(pos, dir, goalDir, goalWeight);
            if (sc > best) { best = sc; bestDir = dir; }
        }

        _moveDir = bestDir;
        _move.BotMove = bestDir;

        TryDash(pos, bestDir);
    }

    private bool _isHunting;

    private float Score(Vector2 pos, Vector2 dir, Vector2 goalDir, float goalWeight)
    {
        Vector2 p1 = pos + dir * 1.6f;
        Vector2 p2 = pos + dir * 3.6f;
        float s = 0f;

        // Vùng nguy hiểm (đang cảnh báo hoặc đang gây sát thương)
        if (HazardZoneManager.IsInHazard(p1, 0.5f)) s -= 100f;
        if (HazardZoneManager.IsInHazard(p2, 0.5f)) s -= 40f;

        // Tường / cây / đá / thùng (layer Wall): đừng đâm đầu vào
        if (_wallMask != 0 && dir != Vector2.zero)
        {
            RaycastHit2D hit = Physics2D.CircleCast(pos, 0.25f, dir, 1.2f, _wallMask);
            if (hit.collider != null && Vector2.Dot(hit.normal, dir) < -0.3f) s -= 25f;
        }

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
        float nearestVisible = float.MaxValue;
        for (int i = 0; i < _foes.Count; i++)
        {
            Foe f = _foes[i];
            if (f.t == null) continue;

            float d = Vector2.Distance(p1, f.t.position);
            float safe = _crowdDist;
            if (f.kind == Kind.Exploder) safe *= 1.8f;
            else if (f.kind == Kind.Boss) safe *= 1.6f;

            if (d < safe) s -= (safe - d) * 4f * Weight(f.kind);
            if (f.los && d < nearestVisible) nearestVisible = d;
        }

        // Giữ khoảng cách mong muốn, chỉ tính với quái nhìn thấy được (không bị tường chắn)
        if (!_stationary && _preferredDist > 0f && nearestVisible < float.MaxValue)
        {
            s -= Mathf.Abs(nearestVisible - _preferredDist) * 0.9f;
        }

        // Đi theo đường tìm được tới món cần nhặt / quái cần săn
        if (goalWeight > 0f)
        {
            s += Vector2.Dot(dir, goalDir) * goalWeight;
        }

        // Kéo nhẹ về giữa map; camper đứng yên là chính (trừ khi đang đi săn)
        s -= Vector2.Distance(p1, center) * (_stationary ? 0.15f : 0.08f);
        if (_stationary && dir == Vector2.zero && goalWeight <= 0f) s += 6f;

        // Quán tính, tránh rung lắc đổi hướng liên tục
        s += Vector2.Dot(dir, _moveDir) * 0.6f;

        return s;
    }

    // Chọn hướng ngẫu nhiên không đâm thẳng vào tường để thoát kẹt.
    private Vector2 PickFreeDirection(Vector2 pos)
    {
        Vector2 fallback = Vector2.zero;
        for (int tries = 0; tries < 10; tries++)
        {
            float a = Random.Range(0f, Mathf.PI * 2f);
            Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            fallback = d;

            if (_wallMask == 0) return d;
            RaycastHit2D hit = Physics2D.CircleCast(pos, 0.25f, d, 1.5f, _wallMask);
            if (hit.collider == null) return d;
        }
        return fallback;
    }

    // ------------------------------------------------------------ Lưới đi được + BFS

    private int CellX(float x)
    {
        return Mathf.Clamp(Mathf.FloorToInt((x - _gmin.x) / Cell), 0, _gw - 1);
    }

    private int CellY(float y)
    {
        return Mathf.Clamp(Mathf.FloorToInt((y - _gmin.y) / Cell), 0, _gh - 1);
    }

    private Vector2 CellCenter(int idx)
    {
        int x = idx % _gw;
        int y = idx / _gw;
        return new Vector2(_gmin.x + (x + 0.5f) * Cell, _gmin.y + (y + 0.5f) * Cell);
    }

    private void BuildGrid()
    {
        ArenaBounds arena = ArenaBounds.Instance;
        if (arena == null) { _walk = null; return; }

        _gmin = arena.Min;
        int w = Mathf.CeilToInt((arena.Max.x - arena.Min.x) / Cell);
        int h = Mathf.CeilToInt((arena.Max.y - arena.Min.y) / Cell);

        if (_walk == null || w != _gw || h != _gh)
        {
            _gw = w;
            _gh = h;
            _walk = new bool[w * h];
            _solid = new bool[w * h];
            _visit = new int[w * h];
            _snapQueue = new int[w * h];
            _dist = new int[w * h];
            _parent = new int[w * h];
            _queue = new int[w * h];
        }

        const float edge = 0.6f;   // khớp _boundsPadding của PlayerMovement
        for (int y = 0; y < _gh; y++)
        {
            for (int x = 0; x < _gw; x++)
            {
                int idx = y * _gw + x;
                Vector2 c = CellCenter(idx);

                bool inside = c.x > arena.Min.x + edge && c.x < arena.Max.x - edge &&
                              c.y > arena.Min.y + edge && c.y < arena.Max.y - edge;

                _walk[idx] = inside &&
                             (_wallMask == 0 || Physics2D.OverlapCircle(c, WalkRadius, _wallMask) == null);
                _solid[idx] = _wallMask != 0 && Physics2D.OverlapCircle(c, 0.2f, _wallMask) != null;
            }
        }
    }

    // Ô đi được gần (x, y) nhất, đi lan qua các ô KHÔNG phải tường (không xuyên tường mỏng).
    // needReached = true: ô tìm được phải nằm trong vùng bot đi tới được (_dist >= 0).
    private int SnapToWalkable(int x, int y, int maxSteps, bool needReached)
    {
        int startIdx = y * _gw + x;
        if (_walk[startIdx] && (!needReached || _dist[startIdx] >= 0)) return startIdx;

        _stamp++;
        int head = 0, tail = 0;
        _snapQueue[tail++] = startIdx;
        _visit[startIdx] = _stamp;
        int levelEnd = tail;
        int depth = 0;

        while (head < tail && depth < maxSteps)
        {
            int cur = _snapQueue[head++];
            int cx = cur % _gw;
            int cy = cur / _gw;

            for (int k = 0; k < 8; k++)
            {
                int nx = cx + Dx[k];
                int ny = cy + Dy[k];
                if (nx < 0 || ny < 0 || nx >= _gw || ny >= _gh) continue;

                int ni = ny * _gw + nx;
                if (_visit[ni] == _stamp) continue;
                if (_solid[ni]) continue;   // không đi xuyên tường

                if (k >= 4 && (_solid[cy * _gw + nx] || _solid[ny * _gw + cx])) continue;

                _visit[ni] = _stamp;

                if (_walk[ni] && (!needReached || _dist[ni] >= 0)) return ni;

                _snapQueue[tail++] = ni;
            }

            if (head == levelEnd)
            {
                depth++;
                levelEnd = tail;
            }
        }

        return -1;
    }

    private bool Bfs(Vector2 from)
    {
        if (_walk == null) return false;

        int start = SnapToWalkable(CellX(from.x), CellY(from.y), 4, false);
        if (start < 0) return false;

        for (int i = 0; i < _dist.Length; i++) _dist[i] = -1;

        int head = 0, tail = 0;
        _queue[tail++] = start;
        _dist[start] = 0;
        _parent[start] = -1;

        while (head < tail)
        {
            int cur = _queue[head++];
            int cx = cur % _gw;
            int cy = cur / _gw;

            for (int k = 0; k < 8; k++)
            {
                int nx = cx + Dx[k];
                int ny = cy + Dy[k];
                if (nx < 0 || ny < 0 || nx >= _gw || ny >= _gh) continue;

                int ni = ny * _gw + nx;
                if (!_walk[ni] || _dist[ni] >= 0) continue;

                // Đi chéo chỉ khi cả hai ô kề đều đi được (khỏi cắt góc tường)
                if (k >= 4 && (!_walk[cy * _gw + nx] || !_walk[ny * _gw + cx])) continue;

                _dist[ni] = _dist[cur] + 1;
                _parent[ni] = cur;
                _queue[tail++] = ni;
            }
        }

        return true;
    }

    // Khoảng cách đi bộ (đơn vị world) tới target; float.MaxValue nếu không có đường.
    // goalCell trả về ô đích đã chọn (để dựng hướng đi). Ô đích chọn theo kiểu không xuyên tường,
    // nên quái đứng sát bên kia hàng rào không bị tính nhầm thành ở ngay bên này.
    private float PathDist(Vector2 target, out int goalCell)
    {
        goalCell = SnapToWalkable(CellX(target.x), CellY(target.y), 4, true);
        if (goalCell < 0) return float.MaxValue;
        return _dist[goalCell] * Cell;
    }

    // Hướng đi cho bước kế tiếp (nhìn trước ~3 ô) trên đường từ vị trí hiện tại tới goalCell.
    private Vector2 DirFromCell(int goalCell, Vector2 pos)
    {
        int steps = _dist[goalCell];
        if (steps <= 0) return Vector2.zero;

        int want = Mathf.Min(3, steps);
        int cur = goalCell;
        while (_dist[cur] > want) cur = _parent[cur];

        Vector2 to = CellCenter(cur) - pos;
        if (to.sqrMagnitude < 0.01f) return Vector2.zero;
        to.Normalize();
        return to;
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

            if (!f.los) continue;   // bị tường chắn: bắn cũng trúng tường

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

        _lastEngage = Time.time;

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
