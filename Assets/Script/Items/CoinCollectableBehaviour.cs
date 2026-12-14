using FMODUnity;
using UnityEngine;

/// Gắn cùng object có Collectable. Khi người chơi chạm vào, cộng coin vào PlayerProfile
/// và ghi nhận vào RunStats (để bảng Game Over hiện số coin nhặt trong lượt này).
/// Đồng thời phát tiếng nhặt coin.
public class CoinCollectableBehaviour : MonoBehaviour, ICollectableBehaviour
{
    [SerializeField]
    private int _value = 1;

    [Header("FMOD")]
    [SerializeField] private EventReference _pickupEvent; // event:/SFX/CoinPickup

    public void OnCollected(GameObject player)
    {
        PlayerProfile.AddCoins(_value);
        RunStats.AddCoins(_value);

        TutorialManager.Instance?.NotifyCoinPickedUp();

        // Collectable huỷ object ngay sau khi nhặt, nên dùng PlayOneShot
        // (tự quản lý vòng đời, không phụ thuộc object này).
        if (!_pickupEvent.IsNull)
            RuntimeManager.PlayOneShot(_pickupEvent, transform.position);
    }
}