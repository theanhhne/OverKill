using UnityEngine;

/// Gắn lên prefab collectable (cùng GameObject với Collectable.cs) để nhặt súng.
public class WeaponCollectableBehaviour : MonoBehaviour, ICollectableBehaviour
{
    [SerializeField] private WeaponData _weapon;
    [SerializeField] private int _bonusAmmo = 20;

    private Vector3 _baseScale;
    private float _ringTimer;

    public WeaponData Weapon => _weapon;

    private void Start()
    {
        _baseScale = transform.localScale;
        if (_weapon == null) return;

        // Prefab gốc có sẵn object "Graphic" mang SpriteRenderer nhưng chưa gán sprite.
        // Dùng lại nó; chỉ tạo mới nếu prefab không có SpriteRenderer nào.
        SpriteRenderer sr = GetComponentInChildren<SpriteRenderer>();
        if (sr == null)
        {
            GameObject icon = new GameObject("Icon");
            icon.transform.SetParent(transform, false);
            sr = icon.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 5;
        }

        if (sr.sprite == null || sr.gameObject.name == "Icon")
            ApplyIcon(sr);
        else
            sr.color = _weapon.color;
    }

    private void ApplyIcon(SpriteRenderer sr)
    {
        if (_weapon.pickupIcon != null)
        {
            sr.sprite = _weapon.pickupIcon;
            sr.color = Color.white;

            // Co về kích thước khoảng 1 unit theo cạnh dài nhất
            Vector2 size = sr.sprite.bounds.size;
            float longest = Mathf.Max(size.x, size.y);
            if (longest > 0f) sr.transform.localScale = Vector3.one * (1f / longest);
        }
        else
        {
            sr.sprite = WeaponVFX.DotSprite;
            sr.color = _weapon.color;
            sr.transform.localScale = Vector3.one * 0.6f;
        }
    }

    private void Update()
    {
        if (_weapon == null) return;

        // Nhấp nhô + phát vòng sáng định kỳ để nổi bật hơn vật phẩm thường
        transform.localScale = _baseScale * (1f + 0.08f * Mathf.Sin(Time.time * 5f));

        _ringTimer += Time.deltaTime;
        if (_ringTimer >= 1.5f)
        {
            _ringTimer = 0f;
            WeaponVFX.Ring(transform.position, new Color(_weapon.color.r, _weapon.color.g, _weapon.color.b, 0.6f), 0.7f, 0.8f);
        }
    }

    public void OnCollected(GameObject player)
    {
        PlayerShoot playerShoot = player.GetComponent<PlayerShoot>();
        if (playerShoot == null || _weapon == null) return;

        playerShoot.EquipWeapon(_weapon, _bonusAmmo);
        playerShoot.PlayReloadSound();

        TutorialManager.Instance?.NotifyWeaponPickedUp();

        WeaponVFX.Burst(player.transform.position, _weapon.color, 12, 5f, 0.45f, 0.16f);

        if (BoosterPopupUI.Instance != null)
            BoosterPopupUI.Instance.Notify(BoosterType.GunUpgrade, _weapon.displayName.ToUpper());
    }
}