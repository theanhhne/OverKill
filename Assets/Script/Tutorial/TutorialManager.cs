using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class TutorialManager : MonoBehaviour
{
    private const string TutorialCompletedKey = "TutorialCompleted";

    // Các bước tutorial
    private const int StepMove = 0;
    private const int StepShoot = 1;
    private const int StepSurvive = 2;
    private const int StepCollectable = 3;

    // Từ bước này trở đi, nút Next đổi thành "Hoàn thành" và bấm sẽ đóng tutorial.
    // (Bước Collectable chỉ hiện khi vật phẩm thật sự xuất hiện nên không đi tới bằng Next.)
    private const int LastManualStep = StepSurvive;

    // Mẹo ngắn hiện một lần khi người chơi gặp lần đầu (sau khi tutorial cơ bản đã xong).
    private enum Tip { None, Ammo, Airdrop, Coin, Hazard }
    private const string TipKeyPrefix = "TutorialTip_";

    public static TutorialManager Instance { get; private set; }

    [Header("Tutorial UI")]
    [SerializeField] private GameObject tutorialPanel;
    [SerializeField] private TMP_Text tutorialTitle;
    [SerializeField] private TMP_Text tutorialText;
    [SerializeField] private Button nextButton;
    [SerializeField] private Button skipButton;

    [Header("Tutorial Settings")]
    [SerializeField] private bool enableTutorial = true;

    [Tooltip("Bật để test lại tutorial dù đã hoàn thành trước đó.")]
    [SerializeField] private bool forceShowTutorial = false;

    [Tooltip("Bước COLLECTABLE tự đóng tutorial sau bấy nhiêu giây nếu chưa nhặt vật phẩm. 0 = không tự đóng.")]
    [SerializeField] private float collectableStepTimeout = 15f;

    [Header("Mẹo (hiện một lần, sau tutorial cơ bản)")]
    [Tooltip("Đạn <= số này thì hiện mẹo về đạn.")]
    [SerializeField] private int lowAmmoThreshold = 15;
    [SerializeField] private float ammoTipTimeout = 10f;
    [SerializeField] private float airdropTipTimeout = 10f;
    [SerializeField] private float coinTipTimeout = 6f;
    [SerializeField] private float hazardTipTimeout = 8f;

    [Header("Chữ trên nút Next")]
    [SerializeField] private string nextLabel = "Next";
    [SerializeField] private string finishLabel = "Finish";

    private int currentStep;
    private bool tutorialActive;
    private float collectableStepStartTime;

    private Tip activeTip = Tip.None;
    // Mẹo đã hiện trong lần chơi này. Chặn hiện lặp kể cả khi forceShowTutorial bật
    // (lúc đó trạng thái "đã xem" không được lưu vào PlayerPrefs).
    private readonly HashSet<Tip> shownThisSession = new HashSet<Tip>();

    // Airdrop chỉ xảy ra thưa thớt nên nếu bị chặn (tutorial cơ bản đang chạy, mẹo khác đang hiện)
    // thì nhớ lại và hiện ngay khi hết bị chặn, miễn là súng còn nằm đó.
    private const float PendingAirdropWindow = 40f;
    private bool airdropPending;
    private float airdropPendingTime;
    private float tipStartTime;
    private float tipTimeout;
    private PlayerShoot playerShoot;

    private readonly string[] titles =
    {
        "MOVE",
        "AIM AND SHOOT",
        "SURVIVE",
        "COLLECTABLE"
    };

    private readonly string[] messages =
    {
        "Dùng WASD hoặc phím mũi tên để di chuyển. Hãy thử di chuyển nhân vật!",
        "Di chuyển để ngắm về phía zombie, sau đó nhấn chuột trái để bắn!",
        "Theo dõi thanh máu, né zombie và tiêu diệt chúng để sống sót!",
        "Một vật phẩm vừa xuất hiện! Di chuyển đến gần nó để nhặt. Vật phẩm có thể giúp bạn hồi phục hoặc tăng sức mạnh vũ khí!"
    };

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("Có nhiều hơn một TutorialManager trong scene!", this);
            enabled = false;
            return;
        }

        Instance = this;

        // Next: sang bước kế tiếp (bước cuối thì đóng tutorial).
        if (nextButton != null)
            nextButton.onClick.AddListener(NextStep);

        // Skip: đóng tutorial ngay.
        if (skipButton != null)
            skipButton.onClick.AddListener(OnSkipPressed);

        if (tutorialPanel != null)
            tutorialPanel.SetActive(false);

        // Tắt tutorial hoàn toàn trong Inspector.
        if (!enableTutorial)
            return;

        // Nếu đã hoàn thành thì không hiện lại, trừ khi đang bật chế độ test.
        if (!forceShowTutorial &&
            PlayerPrefs.GetInt(TutorialCompletedKey, 0) == 1)
        {
            return;
        }

        tutorialActive = true;
        currentStep = StepMove;

        if (tutorialPanel != null)
            tutorialPanel.SetActive(true);

        ShowCurrentStep();
    }

    private void Start()
    {
        if (!enableTutorial)
            return;

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
            playerShoot = player.GetComponent<PlayerShoot>();

        if (playerShoot != null)
            playerShoot.OnAmmoChanged += HandleAmmoChanged;
    }

    private void Update()
    {
        // Mẹo tự đóng sau một lúc.
        if (activeTip != Tip.None)
        {
            if (tipTimeout > 0f && Time.unscaledTime - tipStartTime >= tipTimeout)
                CloseTip();

            return;
        }

        // Airdrop bị chặn trước đó: hiện ngay khi tutorial cơ bản đã xong.
        if (airdropPending)
        {
            if (Time.unscaledTime - airdropPendingTime > PendingAirdropWindow)
                airdropPending = false;
            else if (!tutorialActive)
                TryShowTip(Tip.Airdrop);
        }

        // Không để tutorial kẹt mãi ở bước COLLECTABLE nếu người chơi không nhặt vật phẩm.
        if (!tutorialActive || currentStep != StepCollectable || collectableStepTimeout <= 0f)
            return;

        if (Time.unscaledTime - collectableStepStartTime >= collectableStepTimeout)
            FinishTutorial();
    }

    private void ShowCurrentStep()
    {
        if (currentStep < 0 || currentStep >= messages.Length)
            return;

        if (tutorialTitle != null)
            tutorialTitle.text = titles[currentStep];

        if (tutorialText != null)
            tutorialText.text = messages[currentStep];

        if (nextButton != null)
        {
            TMP_Text buttonText = nextButton.GetComponentInChildren<TMP_Text>();

            if (buttonText != null)
                buttonText.text = currentStep >= LastManualStep ? finishLabel : nextLabel;
        }
    }

    // Bấm Next: sang bước kế tiếp, hoặc đóng tutorial nếu đã tới bước cuối.
    private void NextStep()
    {
        if (activeTip != Tip.None)
        {
            CloseTip();
            return;
        }

        if (!tutorialActive)
            return;

        if (currentStep >= LastManualStep)
        {
            FinishTutorial();
            return;
        }

        currentStep++;
        ShowCurrentStep();
    }

    // Bước 1 -> 2: Người chơi bắt đầu di chuyển.
    public void NotifyMovement()
    {
        if (!tutorialActive || currentStep != StepMove)
            return;

        currentStep = StepShoot;
        ShowCurrentStep();
    }

    // Bước 2 -> 3: Người chơi thực sự bắn đạn.
    public void NotifyShot()
    {
        if (!tutorialActive || currentStep != StepShoot)
            return;

        currentStep = StepSurvive;
        ShowCurrentStep();
    }

    // Collectable xuất hiện: chỉ chuyển sang hướng dẫn nhặt vật phẩm khi người chơi
    // đã qua bước MOVE và SHOOT (đang ở bước SURVIVE). Nếu vật phẩm rơi sớm hơn thì bỏ qua.
    public void NotifyCollectableSpawned()
    {
        if (!tutorialActive || currentStep != StepSurvive)
            return;

        currentStep = StepCollectable;
        collectableStepStartTime = Time.unscaledTime;
        ShowCurrentStep();
    }

    public void NotifyCollectablePickedUp()
    {
        if (!tutorialActive || currentStep != StepCollectable)
            return;

        FinishTutorial();
    }

    private void OnSkipPressed()
    {
        if (activeTip != Tip.None)
        {
            CloseTip();
            return;
        }

        FinishTutorial();
    }

    // ----------------------------------------------------------------- mẹo

    private void HandleAmmoChanged(int current, int max)
    {
        if (current <= lowAmmoThreshold)
            TryShowTip(Tip.Ammo);
    }

    // Hộp tiếp tế vừa vỡ ra và súng đã hiện.
    public void NotifyAirdropLanded()
    {
        if (!enableTutorial || shownThisSession.Contains(Tip.Airdrop))
            return;

        // Người chơi đã di chuyển và bắn rồi, bước SURVIVE chỉ còn là lời nhắc
        // nên đóng nó để nhường chỗ cho hướng dẫn airdrop.
        if (tutorialActive && currentStep == StepSurvive)
            FinishTutorial();

        airdropPending = true;
        airdropPendingTime = Time.unscaledTime;
        TryShowTip(Tip.Airdrop);
    }

    public void NotifyCoinPickedUp()
    {
        TryShowTip(Tip.Coin);
    }

    // Vùng nguy hiểm đầu tiên vừa xuất hiện (đang ở pha cảnh báo).
    public void NotifyHazardWarning()
    {
        TryShowTip(Tip.Hazard);
    }

    public void NotifyAmmoPickedUp()
    {
        if (activeTip == Tip.Ammo)
            CloseTip();
    }

    public void NotifyWeaponPickedUp()
    {
        airdropPending = false;

        if (activeTip == Tip.Airdrop)
            CloseTip();
    }

    private void TryShowTip(Tip tip)
    {
        // Chỉ hiện sau khi tutorial cơ bản xong, và không chồng lên mẹo khác.
        if (!enableTutorial || tutorialActive || activeTip != Tip.None || GameManager.IsGameOver)
            return;

        if (shownThisSession.Contains(tip))
            return;

        string key = TipKeyPrefix + tip;
        if (!forceShowTutorial && PlayerPrefs.GetInt(key, 0) == 1)
            return;

        string title;
        string message;
        float timeout;

        switch (tip)
        {
            case Tip.Ammo:
                title = "AMMO";
                message = "Đạn sắp hết! Hạ zombie để nhặt hộp đạn rơi ra. Hết đạn là không bắn được nữa.";
                timeout = ammoTipTimeout;
                break;
            case Tip.Airdrop:
                title = "AIRDROP";
                message = "Hộp tiếp tế vừa hạ cánh! Chạy tới chỗ có mũi tên để nhặt súng đặc biệt. Súng chỉ dùng được một lúc rồi sẽ hết.";
                timeout = airdropTipTimeout;
                break;
            case Tip.Coin:
                title = "COIN";
                message = "Bạn vừa nhặt coin! Coin được giữ lại sau mỗi ván, dùng để nâng cấp ở màn Upgrade.";
                timeout = coinTipTimeout;
                break;
            case Tip.Hazard:
                title = "HAZARD";
                message = "Vùng đỏ sắp gây sát thương! Chạy ra khỏi vòng tròn trước khi nó bật, hoặc bấm Left Shift để lướt qua.";
                timeout = hazardTipTimeout;
                break;
            default:
                return;
        }

        shownThisSession.Add(tip);
        if (tip == Tip.Airdrop)
            airdropPending = false;
        activeTip = tip;
        tipStartTime = Time.unscaledTime;
        tipTimeout = timeout;

        // Khi test, không ghi đè trạng thái đã lưu.
        if (!forceShowTutorial)
        {
            PlayerPrefs.SetInt(key, 1);
            PlayerPrefs.Save();
        }

        if (tutorialTitle != null)
            tutorialTitle.text = title;

        if (tutorialText != null)
            tutorialText.text = message;

        if (nextButton != null)
        {
            TMP_Text buttonText = nextButton.GetComponentInChildren<TMP_Text>();

            if (buttonText != null)
                buttonText.text = finishLabel;
        }

        if (tutorialPanel != null)
            tutorialPanel.SetActive(true);
    }

    private void CloseTip()
    {
        activeTip = Tip.None;

        if (tutorialPanel != null)
            tutorialPanel.SetActive(false);
    }

    public void FinishTutorial()
    {
        if (!tutorialActive)
            return;

        tutorialActive = false;

        // Khi test, không ghi đè trạng thái hoàn thành đã lưu.
        if (!forceShowTutorial)
        {
            PlayerPrefs.SetInt(TutorialCompletedKey, 1);
            PlayerPrefs.Save();
        }

        if (tutorialPanel != null)
            tutorialPanel.SetActive(false);
    }

    private void OnDestroy()
    {
        if (playerShoot != null)
            playerShoot.OnAmmoChanged -= HandleAmmoChanged;

        if (nextButton != null)
            nextButton.onClick.RemoveListener(NextStep);

        if (skipButton != null)
            skipButton.onClick.RemoveListener(OnSkipPressed);

        if (Instance == this)
            Instance = null;
    }
}