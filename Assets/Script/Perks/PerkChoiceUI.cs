using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// Màn chọn perk (gắn trên PerkChoice.prefab). Chỉ lo HIỂN THỊ và nhận lựa chọn;
/// bốc thẻ, trừ coin, áp hiệu ứng là việc của PerkManager.
///
/// Các ô tham chiếu để trống sẽ tự tìm theo tên object con (Subtitle, Cards, RerollButton, RerollButton/Label).
/// Object này nên để TẮT trong scene; PerkManager tự bật khi cần. Nếu quên tắt, nó tự ẩn lúc vào game.
public class PerkChoiceUI : MonoBehaviour
{
    [Header("Tham chiếu (để trống = tự tìm theo tên)")]
    [SerializeField] private PerkCardView[] _cards;
    [SerializeField] private TMP_Text _subtitle;
    [SerializeField] private Button _rerollButton;
    [SerializeField] private TMP_Text _rerollLabel;

    [Header("Phím chọn thẻ")]
    [SerializeField] private Key[] _cardKeys = { Key.Digit1, Key.Digit2, Key.Digit3 };
    [SerializeField] private Key[] _cardKeysAlt = { Key.Numpad1, Key.Numpad2, Key.Numpad3 };
    [SerializeField] private Key _rerollKey = Key.R;

    public bool IsOpen { get; private set; }

    private Action<PerkDefinition> _onPicked;
    private Action _onReroll;
    private Func<int> _rerollCost;
    private bool _openRequested;
    private bool _resolved;

    // ------------------------------------------------------------------ API

    /// Mở màn chọn với các thẻ cho sẵn.
    /// levelOf: cấp hiện có của thẻ; rerollCost: giá reroll hiện tại (gọi lại mỗi frame để cập nhật nút).
    public void Open(IReadOnlyList<PerkDefinition> choices, Func<PerkDefinition, int> levelOf, string subtitle,
                     Func<int> rerollCost, Action<PerkDefinition> onPicked, Action onReroll)
    {
        _openRequested = true;
        gameObject.SetActive(true);
        Resolve();

        _onPicked = onPicked;
        _onReroll = onReroll;
        _rerollCost = rerollCost;
        IsOpen = true;

        if (_subtitle != null) _subtitle.text = subtitle;
        ShowChoices(choices, levelOf);
        RefreshReroll();
    }

    /// Thay bộ thẻ đang hiện (dùng khi reroll).
    public void ShowChoices(IReadOnlyList<PerkDefinition> choices, Func<PerkDefinition, int> levelOf)
    {
        Resolve();
        for (int i = 0; i < _cards.Length; i++)
        {
            PerkCardView card = _cards[i];
            if (card == null) continue;

            if (choices != null && i < choices.Count && choices[i] != null)
                card.Show(choices[i], levelOf != null ? levelOf(choices[i]) : 0, i);
            else
                card.Hide();
        }
        RefreshReroll();
    }

    public void Close()
    {
        IsOpen = false;
        _openRequested = false;
        _onPicked = null;
        _onReroll = null;
        gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ vòng đời

    private void Awake()
    {
        Resolve();

        foreach (PerkCardView card in _cards)
            if (card != null) card.Clicked += OnCardClicked;

        if (_rerollButton != null) _rerollButton.onClick.AddListener(OnRerollClicked);

        // Đặt sẵn trong scene mà quên tắt -> tự ẩn khi vào game.
        if (!_openRequested) gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (_cards != null)
            foreach (PerkCardView card in _cards)
                if (card != null) card.Clicked -= OnCardClicked;

        if (_rerollButton != null) _rerollButton.onClick.RemoveListener(OnRerollClicked);
    }

    private void Update()
    {
        if (!IsOpen) return;

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            for (int i = 0; i < _cards.Length; i++)
            {
                if (_cards[i] == null) continue;
                if (Pressed(kb, _cardKeys, i) || Pressed(kb, _cardKeysAlt, i))
                {
                    _cards[i].Press();
                    break;
                }
            }

            if (_rerollKey != Key.None && kb[_rerollKey].wasPressedThisFrame) OnRerollClicked();
        }

        RefreshReroll();
    }

    // ------------------------------------------------------------------ xử lý

    private void OnCardClicked(PerkCardView card)
    {
        if (!IsOpen || card == null || card.Perk == null) return;
        _onPicked?.Invoke(card.Perk);
    }

    private void OnRerollClicked()
    {
        if (!IsOpen || !CanAffordReroll()) return;
        _onReroll?.Invoke();
    }

    private void RefreshReroll()
    {
        if (_rerollButton == null) return;

        int cost = _rerollCost != null ? _rerollCost() : 0;
        bool show = cost >= 0;
        _rerollButton.gameObject.SetActive(show);
        if (!show) return;

        _rerollButton.interactable = CanAffordReroll();
        if (_rerollLabel != null) _rerollLabel.text = "REROLL  " + cost;
    }

    private bool CanAffordReroll()
    {
        int cost = _rerollCost != null ? _rerollCost() : 0;
        return cost >= 0 && PlayerProfile.Coins >= cost;
    }

    private static bool Pressed(Keyboard kb, Key[] keys, int index)
    {
        if (keys == null || index >= keys.Length || keys[index] == Key.None) return false;
        return kb[keys[index]].wasPressedThisFrame;
    }

    private void Resolve()
    {
        if (_resolved) return;
        _resolved = true;

        if (_cards == null || _cards.Length == 0)
        {
            Transform cards = transform.Find("Cards");
            _cards = cards != null
                ? cards.GetComponentsInChildren<PerkCardView>(true)
                : GetComponentsInChildren<PerkCardView>(true);
        }

        if (_subtitle == null)
        {
            Transform t = transform.Find("Subtitle");
            if (t != null) _subtitle = t.GetComponent<TMP_Text>();
        }

        if (_rerollButton == null)
        {
            Transform t = transform.Find("RerollButton");
            if (t != null) _rerollButton = t.GetComponent<Button>();
        }

        if (_rerollLabel == null && _rerollButton != null)
        {
            Transform t = _rerollButton.transform.Find("Label");
            if (t != null) _rerollLabel = t.GetComponent<TMP_Text>();
        }
    }
}
