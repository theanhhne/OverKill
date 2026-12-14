using System.Collections.Generic;
using UnityEngine;

public class AmmoCollectableBehaviour : MonoBehaviour, ICollectableBehaviour
{
    [SerializeField]
    private int _ammoAmount = 20;

    private static readonly List<AmmoCollectableBehaviour> _activeInstances = new List<AmmoCollectableBehaviour>();
    public static int ActiveCount => _activeInstances.Count;
    public static IReadOnlyList<AmmoCollectableBehaviour> ActiveInstances => _activeInstances;

    private void OnEnable()
    {
        if (!_activeInstances.Contains(this))
        {
            _activeInstances.Add(this);
        }
    }

    private void OnDisable()
    {
        _activeInstances.Remove(this);
    }

    public void OnCollected(GameObject player)
    {
        PlayerShoot playerShoot = player.GetComponent<PlayerShoot>();

        if (playerShoot != null)
        {
            playerShoot.AddAmmo(_ammoAmount);
            playerShoot.PlayReloadSound();

            TutorialManager.Instance?.NotifyAmmoPickedUp();

            if (BoosterPopupUI.Instance != null)
                BoosterPopupUI.Instance.Notify(BoosterType.Ammo, "+" + _ammoAmount + " AMMO");
        }
    }
}
