using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneManagement : MonoBehaviour
{
    private static string previousMainSceneBeforePortfolio = "GameMode";

    // Education Mode
    public void Home()
    {
        SceneManager.LoadScene("Home (Dashboard)");
    }

    public void News()
    {
        SceneManager.LoadScene("Pusat Berita");
    }

    public void Company()
    {
        SceneManager.LoadScene("Perusahaan");
    }

    public void Market()
    {
        SceneManager.LoadScene("Pasar Saham");
    }

    public void Glosarium()
    {
        SceneManager.LoadScene("Glosarium");
    }

    public void ExitGame()
    {
        Application.Quit();
        Debug.Log("Quit");
    }

    public void Dashboard()
    {
        SceneManager.LoadScene("Home (Dashboard)");
    }

    public void Lesson()
    {
        SceneManager.LoadScene("Home (Pelajaran)");
    }

    public void CandlestickLesson()
    {
        SceneManager.LoadScene("Home (Candlestick)");
    }

    public void Quiz()
    {
        SceneManager.LoadScene("Home (Kuis)");
    }

    // GameMode
    public void GameWatchlist()
    {
        previousMainSceneBeforePortfolio = "GameMode";
        SceneManager.LoadScene("GameMode");
    }

    public void GameMarket()
    {
        previousMainSceneBeforePortfolio = "GameMode (Market)";
        SceneManager.LoadScene("GameMode (Market)");
    }

    public void GamePortofolio()
    {
        string currentScene = SceneManager.GetActiveScene().name;

        if (currentScene == "GameMode" || currentScene == "GameMode (Market)")
        {
            previousMainSceneBeforePortfolio = currentScene;
        }

        SceneManager.LoadScene("GameMode (Portofolio)");
    }

    public void BackFromPortofolio()
    {
        if (previousMainSceneBeforePortfolio == "GameMode (Market)")
        {
            SceneManager.LoadScene("GameMode (Market)");
        }
        else
        {
            SceneManager.LoadScene("GameMode");
        }
    }

    public void GameLog()
    {
        SceneManager.LoadScene("GameMode (Log)");
    }

    public void GameDetailPerusahaan()
    {
        SceneManager.LoadScene("GameMode (Detail Perusahaan)");
    }

    public void Login()
    {
        SceneManager.LoadScene("Login");
    }

    public void MainMenu()
    {
        SceneManager.LoadScene("Main Menu");
    }

    public void Lesson1() 
    {
        SceneManager.LoadScene("Lesson 1");
    }

    public void Lesson2() 
    {
        SceneManager.LoadScene("Lesson 2");
    }

    public void Lesson3() 
    {
        SceneManager.LoadScene("Lesson 3");
    }

    public void Lesson4() 
    {
        SceneManager.LoadScene("Lesson 4");
    }

    public void Lesson5() 
    {
        SceneManager.LoadScene("Lesson 5");
    }

    public void Lesson6() 
    {
        SceneManager.LoadScene("Lesson 6");
    }

    public void Lesson7() 
    {
        SceneManager.LoadScene("Lesson 7");
    }

    public void Lesson8() 
    {
        SceneManager.LoadScene("Lesson 8");
    }
}