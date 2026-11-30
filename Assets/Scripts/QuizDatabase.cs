using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "QuizDatabase", menuName = "StockSim/Quiz Database")]
public class QuizDatabase : ScriptableObject
{
    public enum QuizCategory
    {
        Candle,
        BuySell,
        IndexNews
    }

    public enum QuestionFormat
    {
        MultipleChoice,
        FillInCalculation
    }

    public enum CalculationFormula
    {
        CustomStatic,          // Uses staticCorrectAnswer directly
        MarketCapFromJutaLot,  // {0} = juta lot, {1} = price (1000-5000 flat) -> answer in Miliar
        AverageBuyPrice,       // {0} = lots1, {1} = price1, {2} = lots2, {3} = price2 (exact flat integer)
        NetProfitWithFees,     // {0} = lots, {1} = buyPrice, {2} = sellPrice (0.2% buy fee, 0.3% sell fee)
        BuyTotalWithFee        // {0} = lots, {1} = price (0.2% buy fee)
    }

    [Serializable]
    public class QuizOption
    {
        public string optionText;
        public Sprite optionImage; // Optional: used when answers are candlestick/chart images
        public bool isCorrect;

        [TextArea(2, 4)]
        [Tooltip("Explains why this specific option is right or wrong")]
        public string optionExplanation;
    }

    [Serializable]
    public class QuizQuestion
    {
        [Header("Classification")]
        public QuizCategory category = QuizCategory.Candle;
        public QuestionFormat format = QuestionFormat.MultipleChoice;

        [Header("Question Content")]
        [TextArea(2, 5)]
        public string questionPrompt;
        public Sprite questionImage;

        [Header("Multiple Choice (A-D)")]
        public List<QuizOption> options = new List<QuizOption>(4);

        [Header("Fill-In Calculation Settings")]
        public CalculationFormula formula = CalculationFormula.CustomStatic;
        public int minLots = 1;
        public int maxLots = 20;
        public int minPrice = 1000;
        public int maxPrice = 5000;
        public float staticCorrectAnswer;
        public float answerTolerance = 0.5f;

        [Header("General Summary / Formula Note")]
        [TextArea(2, 4)]
        public string generalExplanation;
    }

    [Header("JSON Auto-Population")]
    [Tooltip("Drag quiz_data.json here to populate the questions list automatically")]
    public TextAsset jsonSource;

    [Header("Quiz Questions")]
    public List<QuizQuestion> questions = new List<QuizQuestion>();

    public void LoadFromJson(TextAsset jsonAsset)
    {
        if (jsonAsset == null || string.IsNullOrWhiteSpace(jsonAsset.text)) return;
        JsonUtility.FromJsonOverwrite(jsonAsset.text, this);
    }

    [ContextMenu("Import From Assigned JSON")]
    public void ImportFromAssignedJson()
    {
        if (jsonSource == null)
        {
            Debug.LogWarning("[QuizDatabase] Assign quiz_data.json to 'Json Source' first!");
            return;
        }

        LoadFromJson(jsonSource);

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.AssetDatabase.SaveAssets();
#endif
        Debug.Log($"[QuizDatabase] Imported {questions.Count} questions from {jsonSource.name}.");
    }
}