using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using TMPro;

public class QuizController : MonoBehaviour
{
    public enum QuizMode
    {
        SingleCategory,
        MixedAll,
<<<<<<< Updated upstream
        SequentialProgression // Candle -> BuySell -> IndexNews -> Mixed
=======
        SequentialProgression
>>>>>>> Stashed changes
    }

    [Serializable]
    public class MultipleChoiceSlot
    {
        public Button button;
        public TMP_Text labelText;
        public Image optionImage;

        [HideInInspector] public Color originalButtonColor = Color.white;
        [HideInInspector] public ColorBlock originalColorBlock;
        [HideInInspector] public bool hasCachedDefaults;
    }

    [Header("Database & Mode")]
    public QuizDatabase database;
    public QuizMode defaultMode = QuizMode.SingleCategory;
    public QuizDatabase.QuizCategory startingCategory = QuizDatabase.QuizCategory.Candle;
    [Tooltip("Used only when Mode is SequentialProgression")]
    public int questionsPerStage = 5;

    [Header("Questions Per Quiz Session (0 = Unlimited)")]
    public int tier0QuestionsPerQuiz = 3;
    public int tier1QuestionsPerQuiz = 3;
    [Tooltip("Hard difficulty is capped at 1 question per quiz")]
    public int tier2QuestionsPerQuiz = 1;

    [Header("Cash Rewards Per Correct Answer")]
    public float tier0CashReward = 5000000f;
    public float tier1CashReward = 10000000f;
    [Range(0f, 1f)]
    [Tooltip("0.10 = 10% of the player's total Net Worth")]
    public float tier2NetWorthRewardPercent = 0.10f;

    [Header("Optional Panel Root (Used if not returning to another scene)")]
    public GameObject quizPanelRoot;

    [Header("Question UI")]
    public TMP_Text categoryHeaderText;
    public TMP_Text questionPromptText; // Attach GlossaryDiscoverableText here to auto-link terms
    public Image questionPromptImage;

    [Header("Answering Method Parents")]
    public GameObject multipleChoiceParent;
    public GameObject fillInParent;

    [Header("Multiple Choice Slots (4 Buttons: A-D)")]
    public MultipleChoiceSlot[] choiceSlots = new MultipleChoiceSlot[4];

    [Header("Fill-In Calculation Controls")]
    public TMP_InputField fillInInputField;
    public Button submitFillInButton;

    [Header("Feedback & Navigation")]
    public GameObject feedbackPanel;
    [Tooltip("Assign the feedback background, banner, or status icon Image to tint green (#1FBA77) or red (#E63946)")]
    public Image feedbackStatusImage;
    public TMP_Text feedbackResultText;
    public TMP_Text explanationText;
    public Button nextQuestionButton;
    public TMP_Text nextQuestionButtonText; // Optional: changes to "Selesai" on the final question
    public TMP_Text scoreText;

    public event Action<int, int> OnQuizSessionFinished;

    // Feedback colors
    private static readonly Color32 CORRECT_GREEN = new Color32(0x1F, 0xBA, 0x77, 0xFF); // #1FBA77
    private static readonly Color32 WRONG_RED = new Color32(0xE6, 0x39, 0x46, 0xFF);     // #E63946
    private static readonly CultureInfo ID_CULTURE = new CultureInfo("id-ID");

    // Static fee constants (0.2% buy, 0.3% sell)
    private const float BUY_FEE_RATE = 0.002f;
    private const float SELL_FEE_RATE = 0.003f;
    private const int SHARES_PER_LOT = 100;

    // Persists across scene unloads so questions don't repeat during a simulation run
    private static readonly HashSet<string> usedQuestionPromptsInRun = new HashSet<string>();

    // Internal state
    private QuizMode activeMode;
    private QuizDatabase.QuizCategory activeCategory;
    private bool inMixedPhase;
    private int answeredInCurrentStage;
    private int currentSessionLimit;
    private int totalScore;
    private int totalAnswered;

    private bool returnToSceneOnFinish;
    private bool wasLoadedAdditively;
    private string returnSceneName;

    private readonly Queue<QuizDatabase.QuizQuestion> questionQueue = new Queue<QuizDatabase.QuizQuestion>();
    private QuizDatabase.QuizQuestion activeQuestion;
    private List<QuizDatabase.QuizOption> activeShuffledOptions = new List<QuizDatabase.QuizOption>();
    private float activeExpectedAnswer;
    private string activeResolvedExplanation;
    private bool questionAnswered;
    private Color originalFeedbackColor = Color.white;

    private void Awake()
    {
        if (feedbackStatusImage != null)
        {
            originalFeedbackColor = feedbackStatusImage.color;
        }

        if (choiceSlots != null)
        {
            foreach (var slot in choiceSlots)
            {
                CacheButtonDefaults(slot);
            }
        }

        EnsureDatabaseLoaded();
    }

    private void Start()
    {
        if (submitFillInButton != null)
        {
            submitFillInButton.onClick.RemoveAllListeners();
            submitFillInButton.onClick.AddListener(OnSubmitFillIn);
        }

        if (nextQuestionButton != null)
        {
            nextQuestionButton.onClick.RemoveAllListeners();
            nextQuestionButton.onClick.AddListener(OnNextButtonClicked);
        }

        // Check if this scene was launched from EduDay's 4-day notification
        if (QuizSessionRequest.Consume(out var requestedTier, out bool loadedAdditively, out string originScene))
        {
            returnToSceneOnFinish = true;
            wasLoadedAdditively = loadedAdditively;
            returnSceneName = originScene;
            StartCategoryQuiz(requestedTier);
            return;
        }

        // Fallback if testing the Quiz scene directly in Play mode
        returnToSceneOnFinish = false;
        if (defaultMode == QuizMode.MixedAll)
            StartMixedQuiz();
        else if (defaultMode == QuizMode.SequentialProgression)
            StartSequentialProgression();
        else
            StartCategoryQuiz(startingCategory);
    }

    private void EnsureDatabaseLoaded()
    {
        if (database == null)
        {
            database = Resources.Load<QuizDatabase>("QuizDatabase");
        }

        if (database == null)
        {
            TextAsset fallbackJson = Resources.Load<TextAsset>("quiz_data");
            if (fallbackJson != null)
            {
                database = ScriptableObject.CreateInstance<QuizDatabase>();
                database.LoadFromJson(fallbackJson);
            }
        }
        else if (database.jsonSource != null)
        {
            database.LoadFromJson(database.jsonSource);
        }
    }

    // --- PUBLIC ENTRY POINTS ---

    public void StartCandleQuiz() => StartCategoryQuiz(QuizDatabase.QuizCategory.Candle);
    public void StartBuySellQuiz() => StartCategoryQuiz(QuizDatabase.QuizCategory.BuySell);
    public void StartIndexNewsQuiz() => StartCategoryQuiz(QuizDatabase.QuizCategory.IndexNews);

    public void StartCategoryQuiz(QuizDatabase.QuizCategory category)
    {
        EnsureDatabaseLoaded();
        activeMode = QuizMode.SingleCategory;
        activeCategory = category;
        inMixedPhase = false;
        currentSessionLimit = GetQuestionLimitForCategory(category);
        ResetStatsAndRefillQueue();
        LoadNextQuestion();
    }

    public void StartMixedQuiz()
    {
        EnsureDatabaseLoaded();
        activeMode = QuizMode.MixedAll;
        inMixedPhase = true;
        currentSessionLimit = 0;
        ResetStatsAndRefillQueue();
        LoadNextQuestion();
    }

    public void StartSequentialProgression()
    {
        EnsureDatabaseLoaded();
        activeMode = QuizMode.SequentialProgression;
        activeCategory = QuizDatabase.QuizCategory.Candle;
        inMixedPhase = false;
        currentSessionLimit = 0;
        ResetStatsAndRefillQueue();
        LoadNextQuestion();
    }

    public static void ResetRunHistory()
    {
        usedQuestionPromptsInRun.Clear();
    }

    private int GetQuestionLimitForCategory(QuizDatabase.QuizCategory category)
    {
        switch (category)
        {
            case QuizDatabase.QuizCategory.tier0: return Mathf.Max(0, tier0QuestionsPerQuiz);
            case QuizDatabase.QuizCategory.tier1: return Mathf.Max(0, tier1QuestionsPerQuiz);
            case QuizDatabase.QuizCategory.tier2: return 1; // Always 1 question for Hard difficulty
            default: return 0;
        }
    }

    private void ResetStatsAndRefillQueue()
    {
        totalScore = 0;
        totalAnswered = 0;
        answeredInCurrentStage = 0;
        RefillQueueForCurrentState();
        UpdateScoreUI();
    }

    private void RefillQueueForCurrentState()
    {
        questionQueue.Clear();
        if (database == null || database.questions == null) return;

        List<QuizDatabase.QuizQuestion> fullPool = (inMixedPhase
            ? database.questions
            : database.questions.Where(q => q.category == activeCategory)).ToList();

        if (fullPool.Count == 0) return;

        List<QuizDatabase.QuizQuestion> unusedPool = fullPool
            .Where(q => !usedQuestionPromptsInRun.Contains(q.questionPrompt))
            .ToList();

        if (unusedPool.Count == 0)
        {
            foreach (var q in fullPool) usedQuestionPromptsInRun.Remove(q.questionPrompt);
            unusedPool = new List<QuizDatabase.QuizQuestion>(fullPool);
        }

        // Fisher-Yates shuffle
        for (int i = unusedPool.Count - 1; i > 0; i--)
        {
            int swapIndex = UnityEngine.Random.Range(0, i + 1);
            (unusedPool[i], unusedPool[swapIndex]) = (unusedPool[swapIndex], unusedPool[i]);
        }

        int countToEnqueue = currentSessionLimit > 0
            ? Mathf.Min(currentSessionLimit, unusedPool.Count)
            : unusedPool.Count;

        for (int i = 0; i < countToEnqueue; i++)
        {
            questionQueue.Enqueue(unusedPool[i]);
        }
    }

    // --- QUESTION FLOW ---

    private void OnNextButtonClicked()
    {
        if (currentSessionLimit > 0 && totalAnswered >= currentSessionLimit)
        {
            if (feedbackPanel != null) feedbackPanel.SetActive(false);
            OnQuizSessionFinished?.Invoke(totalScore, totalAnswered);

            if (returnToSceneOnFinish)
            {
                if (wasLoadedAdditively)
                {
                    SceneManager.UnloadSceneAsync(gameObject.scene);
                }
                else if (!string.IsNullOrEmpty(returnSceneName))
                {
                    SceneManager.LoadScene(returnSceneName, LoadSceneMode.Single);
                }
            }
            else if (quizPanelRoot != null)
            {
                quizPanelRoot.SetActive(false);
            }
            return;
        }

        LoadNextQuestion();
    }

    public void LoadNextQuestion()
    {
        questionAnswered = false;
        if (feedbackPanel != null) feedbackPanel.SetActive(false);
        if (feedbackStatusImage != null) feedbackStatusImage.color = originalFeedbackColor;

        if (activeMode == QuizMode.SequentialProgression && !inMixedPhase && answeredInCurrentStage >= questionsPerStage)
        {
            AdvanceSequentialCategory();
        }

        if (questionQueue.Count == 0)
        {
            RefillQueueForCurrentState();
        }

        if (questionQueue.Count == 0)
        {
            Debug.LogWarning("[QuizController] No questions found for the active category!");
            return;
        }

        activeQuestion = questionQueue.Dequeue();
        usedQuestionPromptsInRun.Add(activeQuestion.questionPrompt);

        string resolvedPrompt = ResolveQuestionData(activeQuestion);

        if (categoryHeaderText != null)
        {
            if (inMixedPhase)
            {
                categoryHeaderText.text = $"Mixed ({GetCategoryDisplayName(activeQuestion.category)}) • Soal #{totalAnswered + 1}";
            }
            else if (currentSessionLimit > 0)
            {
                categoryHeaderText.text = $"{GetCategoryDisplayName(activeCategory)} • Soal {totalAnswered + 1}/{currentSessionLimit}";
            }
            else
            {
                categoryHeaderText.text = $"{GetCategoryDisplayName(activeCategory)} • Soal #{answeredInCurrentStage + 1}";
            }
        }

        if (questionPromptText != null)
        {
            questionPromptText.text = resolvedPrompt;
        }

        if (questionPromptImage != null)
        {
            bool hasPromptImage = activeQuestion.questionImage != null;
            questionPromptImage.gameObject.SetActive(hasPromptImage);
            if (hasPromptImage) questionPromptImage.sprite = activeQuestion.questionImage;
        }

        bool isMultipleChoice = activeQuestion.format == QuizDatabase.QuestionFormat.MultipleChoice;
        if (multipleChoiceParent != null) multipleChoiceParent.SetActive(isMultipleChoice);
        if (fillInParent != null) fillInParent.SetActive(!isMultipleChoice);

        if (isMultipleChoice)
            SetupMultipleChoiceUI(activeQuestion);
        else
            SetupFillInUI();
    }

    private void AdvanceSequentialCategory()
    {
        answeredInCurrentStage = 0;
        switch (activeCategory)
        {
<<<<<<< Updated upstream
            case QuizDatabase.QuizCategory.Candle:
                activeCategory = QuizDatabase.QuizCategory.BuySell;
                break;
            case QuizDatabase.QuizCategory.BuySell:
                activeCategory = QuizDatabase.QuizCategory.IndexNews;
=======
            case QuizDatabase.QuizCategory.tier0:
                activeCategory = QuizDatabase.QuizCategory.tier1;
                break;
            case QuizDatabase.QuizCategory.tier1:
                activeCategory = QuizDatabase.QuizCategory.tier2;
>>>>>>> Stashed changes
                break;
            case QuizDatabase.QuizCategory.IndexNews:
                inMixedPhase = true;
                break;
        }
        RefillQueueForCurrentState();
    }

    private string GetCategoryDisplayName(QuizDatabase.QuizCategory cat)
    {
        switch (cat)
        {
            case QuizDatabase.QuizCategory.Candle: return "Kuis 1: Candle";
            case QuizDatabase.QuizCategory.BuySell: return "Kuis 2: Jual Beli";
            case QuizDatabase.QuizCategory.IndexNews: return "Kuis 3: Basic, Indeks & News";
            default: return cat.ToString();
        }
    }

    // --- DYNAMIC FLAT-NUMBER MATH GENERATOR ---

    private int GetRandomFlatPrice(int minPrice, int maxPrice)
    {
        int clampedMin = Mathf.Max(1000, minPrice);
        int clampedMax = Mathf.Min(5000, maxPrice);
        int minStep = Mathf.CeilToInt(clampedMin / 100f);
        int maxStep = Mathf.FloorToInt(clampedMax / 100f);
        if (maxStep < minStep) maxStep = minStep;
        return UnityEngine.Random.Range(minStep, maxStep + 1) * 100;
    }

    private string ResolveQuestionData(QuizDatabase.QuizQuestion q)
    {
        activeResolvedExplanation = q.generalExplanation;

        if (q.format == QuizDatabase.QuestionFormat.MultipleChoice ||
            q.formula == QuizDatabase.CalculationFormula.CustomStatic)
        {
            activeExpectedAnswer = q.staticCorrectAnswer;
            return q.questionPrompt;
        }

        int safeMinLots = Mathf.Max(1, q.minLots);
        int safeMaxLots = Mathf.Max(safeMinLots, q.maxLots);

        switch (q.formula)
        {
            case QuizDatabase.CalculationFormula.MarketCapFromJutaLot:
            {
                int minStep = Mathf.Max(1, Mathf.CeilToInt(safeMinLots / 10f));
                int maxStep = Mathf.Max(minStep, Mathf.FloorToInt(safeMaxLots / 10f));
                int jutaLot = UnityEngine.Random.Range(minStep, maxStep + 1) * 10;
                int price = GetRandomFlatPrice(q.minPrice, q.maxPrice);

                long totalShares = (long)jutaLot * 1_000_000L * SHARES_PER_LOT;
                long marketCapMiliar = (totalShares * price) / 1_000_000_000L;
                activeExpectedAnswer = marketCapMiliar;

                activeResolvedExplanation =
                    $"{jutaLot} juta lot × 100 lembar = {totalShares / 1_000_000_000L} Miliar lembar saham.\n" +
                    $"Market Cap = {totalShares / 1_000_000_000L} Miliar × Rp{price:N0} = Rp{marketCapMiliar:N0} Miliar (atau Rp{marketCapMiliar / 1000f:0.##} Triliun).";

                return string.Format(q.questionPrompt, jutaLot, price.ToString("N0"));
            }

            case QuizDatabase.CalculationFormula.AverageBuyPrice:
            {
                int[][] cleanLotPairs = new int[][]
                {
                    new[] { 1, 1 },
                    new[] { 3, 1 },
                    new[] { 3, 2 },
                    new[] { 4, 1 },
                    new[] { 6, 4 },
                    new[] { 7, 3 },
                    new[] { 8, 2 }
                };

                int[] pair = cleanLotPairs[UnityEngine.Random.Range(0, cleanLotPairs.Length)];
                int lots1 = pair[0];
                int lots2 = pair[1];
                int totalLots = lots1 + lots2;

                int price1 = GetRandomFlatPrice(q.minPrice, q.maxPrice);
                int price2 = GetRandomFlatPrice(q.minPrice, q.maxPrice);
                if (price2 == price1)
                {
                    price2 = price1 <= 4500 ? price1 + 500 : price1 - 500;
                }

                int totalWeighted = (lots1 * price1) + (lots2 * price2);
                int avgPrice = totalWeighted / totalLots;
                activeExpectedAnswer = avgPrice;

                activeResolvedExplanation =
                    $"Total nilai beli = ({lots1} lot × Rp{price1:N0}) + ({lots2} lot × Rp{price2:N0}) = Rp{totalWeighted * SHARES_PER_LOT:N0}.\n" +
                    $"Harga Average = Rp{totalWeighted:N0} ÷ {totalLots} lot = Rp{avgPrice:N0} per lembar.";

                return string.Format(q.questionPrompt, lots1, price1.ToString("N0"), lots2, price2.ToString("N0"));
            }

            case QuizDatabase.CalculationFormula.NetProfitWithFees:
            {
                int lots = UnityEngine.Random.Range(safeMinLots, safeMaxLots + 1);
                int buyPrice = GetRandomFlatPrice(q.minPrice, Mathf.Min(4500, q.maxPrice));
                int sellPrice = GetRandomFlatPrice(buyPrice + 200, q.maxPrice);

                int grossBuy = lots * SHARES_PER_LOT * buyPrice;
                int buyFee = Mathf.RoundToInt(grossBuy * BUY_FEE_RATE);
                int totalBuyCost = grossBuy + buyFee;

                int grossSell = lots * SHARES_PER_LOT * sellPrice;
                int sellFee = Mathf.RoundToInt(grossSell * SELL_FEE_RATE);
                int netSellRevenue = grossSell - sellFee;

                int netProfit = netSellRevenue - totalBuyCost;
                activeExpectedAnswer = netProfit;

                activeResolvedExplanation =
                    $"Modal Beli: ({lots} × 100 × Rp{buyPrice:N0}) + fee 0,2% (Rp{buyFee:N0}) = Rp{totalBuyCost:N0}.\n" +
                    $"Hasil Jual: ({lots} × 100 × Rp{sellPrice:N0}) - fee 0,3% (Rp{sellFee:N0}) = Rp{netSellRevenue:N0}.\n" +
                    $"Keuntungan Bersih = Rp{netSellRevenue:N0} - Rp{totalBuyCost:N0} = Rp{netProfit:N0}.";

                return string.Format(q.questionPrompt, lots, buyPrice.ToString("N0"), sellPrice.ToString("N0"));
            }

            case QuizDatabase.CalculationFormula.BuyTotalWithFee:
            {
                int lots = UnityEngine.Random.Range(safeMinLots, safeMaxLots + 1);
                int price = GetRandomFlatPrice(q.minPrice, q.maxPrice);

                int grossBuy = lots * SHARES_PER_LOT * price;
                int buyFee = Mathf.RoundToInt(grossBuy * BUY_FEE_RATE);
                int totalBuyCost = grossBuy + buyFee;
                activeExpectedAnswer = totalBuyCost;

                activeResolvedExplanation =
                    $"Nilai Saham = {lots} lot × 100 lembar × Rp{price:N0} = Rp{grossBuy:N0}.\n" +
                    $"Fee Beli (0,2%) = Rp{buyFee:N0}.\n" +
                    $"Total Dibayar = Rp{grossBuy:N0} + Rp{buyFee:N0} = Rp{totalBuyCost:N0}.";

                return string.Format(q.questionPrompt, lots, price.ToString("N0"));
            }
        }

        return q.questionPrompt;
    }

    // --- MULTIPLE CHOICE SHUFFLING, COLOR FEEDBACK & EXPLANATIONS ---

    private void CacheButtonDefaults(MultipleChoiceSlot slot)
    {
        if (slot == null || slot.button == null || slot.hasCachedDefaults) return;

        Graphic target = slot.button.targetGraphic != null ? slot.button.targetGraphic : slot.button.image;
        if (target != null)
        {
            slot.originalButtonColor = target.color;
        }

        slot.originalColorBlock = slot.button.colors;
        slot.hasCachedDefaults = true;
    }

    private void ResetButtonVisuals(MultipleChoiceSlot slot)
    {
        if (slot == null || slot.button == null) return;
        CacheButtonDefaults(slot);

        slot.button.colors = slot.originalColorBlock;
        Graphic target = slot.button.targetGraphic != null ? slot.button.targetGraphic : slot.button.image;
        if (target != null)
        {
            target.color = slot.originalButtonColor;
        }
    }

    private void HighlightChosenButton(MultipleChoiceSlot slot, bool isCorrect)
    {
        if (slot == null || slot.button == null) return;
        CacheButtonDefaults(slot);

        Color chosenColor = isCorrect ? CORRECT_GREEN : WRONG_RED;
        chosenColor.a = slot.originalButtonColor.a;

        Graphic target = slot.button.targetGraphic != null ? slot.button.targetGraphic : slot.button.image;
        if (target != null)
        {
            target.color = chosenColor;
        }

        ColorBlock cb = slot.originalColorBlock;
        cb.normalColor = Color.white;
        cb.highlightedColor = Color.white;
        cb.pressedColor = Color.white;
        cb.selectedColor = Color.white;
        cb.disabledColor = Color.white;
        slot.button.colors = cb;
    }

    private void SetupMultipleChoiceUI(QuizDatabase.QuizQuestion q)
    {
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }

        activeShuffledOptions = new List<QuizDatabase.QuizOption>(q.options);

        for (int i = activeShuffledOptions.Count - 1; i > 0; i--)
        {
            int swapIndex = UnityEngine.Random.Range(0, i + 1);
            (activeShuffledOptions[i], activeShuffledOptions[swapIndex]) = (activeShuffledOptions[swapIndex], activeShuffledOptions[i]);
        }

        string[] prefixes = { "A", "B", "C", "D" };

        for (int i = 0; i < choiceSlots.Length; i++)
        {
            MultipleChoiceSlot slot = choiceSlots[i];
            if (slot.button == null) continue;

            ResetButtonVisuals(slot);

            if (i < activeShuffledOptions.Count)
            {
                slot.button.gameObject.SetActive(true);
                slot.button.interactable = true;

                QuizDatabase.QuizOption opt = activeShuffledOptions[i];
                string letter = i < prefixes.Length ? prefixes[i] : "";

                if (slot.labelText != null)
                {
                    slot.labelText.text = string.IsNullOrWhiteSpace(opt.optionText)
                        ? letter
                        : $"{letter}. {opt.optionText}";
                }

                if (slot.optionImage != null)
                {
                    bool hasSprite = opt.optionImage != null;
                    slot.optionImage.gameObject.SetActive(hasSprite);
                    if (hasSprite) slot.optionImage.sprite = opt.optionImage;
                }

                int capturedIndex = i;
                slot.button.onClick.RemoveAllListeners();
                slot.button.onClick.AddListener(() => OnChoiceSelected(capturedIndex));
            }
            else
            {
                slot.button.gameObject.SetActive(false);
            }
        }
    }

    private void OnChoiceSelected(int slotIndex)
    {
        if (questionAnswered || slotIndex < 0 || slotIndex >= activeShuffledOptions.Count) return;

        QuizDatabase.QuizOption chosen = activeShuffledOptions[slotIndex];
        QuizDatabase.QuizOption correctOpt = activeShuffledOptions.FirstOrDefault(o => o.isCorrect);

        HighlightChosenButton(choiceSlots[slotIndex], chosen.isCorrect);

        foreach (var slot in choiceSlots)
        {
            if (slot.button != null) slot.button.interactable = false;
        }

        string detailedFeedback;
        if (chosen.isCorrect)
        {
            detailedFeedback = !string.IsNullOrWhiteSpace(chosen.optionExplanation)
                ? chosen.optionExplanation
                : activeResolvedExplanation;
        }
        else
        {
            string whyWrong = !string.IsNullOrWhiteSpace(chosen.optionExplanation)
                ? chosen.optionExplanation
                : "Pilihan tersebut kurang tepat.";

            string whyRight = (correctOpt != null && !string.IsNullOrWhiteSpace(correctOpt.optionExplanation))
                ? $"\n\n<b>Jawaban yang tepat ({correctOpt.optionText}):</b>\n{correctOpt.optionExplanation}"
                : (!string.IsNullOrWhiteSpace(activeResolvedExplanation) ? $"\n\n{activeResolvedExplanation}" : "");

            detailedFeedback = whyWrong + whyRight;
        }

        FinalizeAnswer(chosen.isCorrect, detailedFeedback, correctOpt != null ? correctOpt.optionText : "");
    }

    // --- FILL-IN CALCULATION VALIDATION ---

    private void SetupFillInUI()
    {
        if (fillInInputField != null)
        {
            fillInInputField.text = "";
            fillInInputField.interactable = true;
            fillInInputField.Select();
        }

        if (submitFillInButton != null)
        {
            submitFillInButton.interactable = true;
        }
    }

    public void OnSubmitFillIn()
    {
        if (questionAnswered || fillInInputField == null) return;

        if (!TryParseNumericInput(fillInInputField.text, out float playerValue))
        {
            if (feedbackStatusImage != null) feedbackStatusImage.color = originalFeedbackColor;
            if (feedbackPanel != null) feedbackPanel.SetActive(true);
            if (feedbackResultText != null) feedbackResultText.text = "<color=yellow>Masukkan angka yang valid.</color>";
            return;
        }

        fillInInputField.interactable = false;
        if (submitFillInButton != null) submitFillInButton.interactable = false;

        bool isCorrect = Mathf.Abs(playerValue - activeExpectedAnswer) <= activeQuestion.answerTolerance;
        FinalizeAnswer(isCorrect, activeResolvedExplanation, activeExpectedAnswer.ToString("N0"));
    }

    private bool TryParseNumericInput(string rawInput, out float result)
    {
        result = 0f;
        if (string.IsNullOrWhiteSpace(rawInput)) return false;

        string cleaned = Regex.Replace(rawInput, @"(?i)(rp|miliar|triliun|%|\s)", "");
        cleaned = cleaned.Replace(".", "").Replace(",", "");

        return float.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
    }

    // --- CASH REWARD CALCULATION & PAYOUT ---

    private float AwardQuizReward(QuizDatabase.QuizCategory tier)
    {
        if (PortfolioManager.Instance == null)
        {
            Debug.LogWarning("[QuizController] PortfolioManager.Instance not found; cash reward skipped.");
            return 0f;
        }

        float rewardAmount = 0f;
        switch (tier)
        {
            case QuizDatabase.QuizCategory.tier0:
                rewardAmount = tier0CashReward;
                Debug.Log("Gained 5M");
                break;

            case QuizDatabase.QuizCategory.tier1:
                rewardAmount = tier1CashReward;
                Debug.Log("Gained 10M");
                break;

            case QuizDatabase.QuizCategory.tier2:
                float currentNetWorth = PortfolioManager.Instance.GetTotalNetWorth();
                rewardAmount = Mathf.Round(currentNetWorth * tier2NetWorthRewardPercent);
                Debug.Log("Gained " + rewardAmount);
                break;
        }

        if (rewardAmount > 0f)
        {
            PortfolioManager.Instance.AddCash(rewardAmount);
        }

        return rewardAmount;
    }

    // --- SHARED COMPLETION & SCORING ---

    private void FinalizeAnswer(bool isCorrect, string detailedExplanation, string correctLabel)
    {
        questionAnswered = true;
        totalAnswered++;
        answeredInCurrentStage++;

        float earnedCash = 0f;
        if (isCorrect)
        {
            totalScore++;
            QuizDatabase.QuizCategory rewardTier = activeQuestion != null ? activeQuestion.category : activeCategory;
            earnedCash = AwardQuizReward(rewardTier);
        }

        UpdateScoreUI();

        bool isLastQuestionInSession = currentSessionLimit > 0 && totalAnswered >= currentSessionLimit;
        if (nextQuestionButtonText != null)
        {
            nextQuestionButtonText.text = isLastQuestionInSession ? "Selesai" : "Lanjut";
        }

        if (feedbackStatusImage != null)
        {
            Color targetColor = isCorrect ? CORRECT_GREEN : WRONG_RED;
            targetColor.a = originalFeedbackColor.a;
            feedbackStatusImage.color = targetColor;
        }

        if (feedbackPanel != null) feedbackPanel.SetActive(true);

        if (feedbackResultText != null)
        {
            if (isCorrect)
            {
                string rewardTag = earnedCash > 0f
                    ? $" (+Rp{earnedCash.ToString("N0", ID_CULTURE)})"
                    : "";
                feedbackResultText.text = $"<color=#1FBA77>Benar!{rewardTag}</color>";
            }
            else
            {
                feedbackResultText.text = $"<color=#E63946>Kurang Tepat!</color> Jawaban: <b>{correctLabel}</b>";
            }
        }

        if (explanationText != null)
        {
            explanationText.text = detailedExplanation;
        }
    }

    private void UpdateScoreUI()
    {
        if (scoreText != null)
        {
            scoreText.text = $"Skor: {totalScore}/{totalAnswered}";
        }
    }
}