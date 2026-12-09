using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// A Plataforma link that arrives while a game session is running closes that session and discards it (nothing of it is
/// saved or uploaded, and a Plataforma launch it belonged to is dropped without /complete), then goes back to the start
/// screen, which redeems the new link. A session that is already finished (closing screen) is kept, as if the applicator
/// had tapped continue. On the start screen itself the link is handled by FirebaseAnonymousLoginUI.
/// </summary>
public static class PlataformaLinkInterrupt
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        PlataformaDeepLink.LaunchRequested -= OnLink;
        PlataformaDeepLink.LaunchRequested += OnLink;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnLink(string _) => TryInterrupt();

    //A link that arrived while the start screen was already loading the first scene of the session is handled here
    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryInterrupt();

    /// <summary>The start screen is item 0 of the sequence: any later item means a session was started.</summary>
    public static bool SessionRunning => GameSequencesList.Instance != null && GameSequencesList.Instance.goToGameGroupIdx > 0;

    static void TryInterrupt()
    {
        if (PlataformaDeepLink.PendingToken == null || !SessionRunning) return;
        //Still on the start screen (Historias loads the story from there): wait for the session's scene
        if (Object.FindObjectOfType<FirebaseAnonymousLoginUI>() != null) return;
        if (OnClosingScreenOfAFinishedSession) FinishSessionForNewLaunch();
        else DiscardSessionForNewLaunch();
    }

    //The child already finished (the closing screen is showing and the session is Finalizado): it is kept
    static bool OnClosingScreenOfAFinishedSession =>
        Object.FindObjectOfType<ClosingController>() != null && TimeManager.Instance.gameState == SessionStateLeft.Finalizado;

    //Same as the applicator tapping continue on the closing screen: the session is saved as finished and the app goes
    //back to the start screen, which redeems the new link
    static void FinishSessionForNewLaunch()
    {
        Debug.LogWarning("Plataforma: a new launch arrived on the closing screen, the finished session is kept");
        GameSequencesList.Instance.GoToNextItemInList();
    }

    static void DiscardSessionForNewLaunch()
    {
        Debug.LogWarning("Plataforma: a new launch arrived during a session, the session is discarded");
        if (DialoguesDisplayerUI.Instance != null) DialoguesDisplayerUI.Instance.UnloadAllImages();
        PlataformaSession.End();
        UserDataManager.DiscardCurrentSession();
        //Rewrites the local save without the discarded documents, so they can't come back if the app is closed now
        UserDataManager.Instance.SaveDataToRemoteDataBase();
        GameSequencesList.Instance.ResetSequence();
        GameSequencesList.Instance.GoToNextItemInList();
    }
}
