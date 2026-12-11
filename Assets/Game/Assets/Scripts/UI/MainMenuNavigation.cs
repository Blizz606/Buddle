using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed class MainMenuNavigation : MonoBehaviour
{
    [Header("Main Menu")]
    [SerializeField] private Button playButton;
    [SerializeField] private Button accountButton;

    [Header("Play Menu")]
    [SerializeField] private GameObject playMenu;
    [SerializeField] private GameObject hostCard;
    [SerializeField] private Button hostButton;
    [SerializeField] private GameObject hostScreen;
    [SerializeField] private Button hostScreenCloseButton;
    [SerializeField] private GameObject joinCard;
    [SerializeField] private Button joinButton;
    [SerializeField] private GameObject enterCodeScreen;
    [SerializeField] private Button playMenuCloseButton;

    [Header("Account Menu")]
    [SerializeField] private GameObject accountMenu;
    [SerializeField] private Button accountMenuCloseButton;

    [Header("Transition")]
    [SerializeField, Min(0.01f)] private float transitionDuration = 0.24f;
    [SerializeField, Range(0.5f, 1f)] private float hiddenScale = 0.92f;
    [SerializeField] private AnimationCurve transitionCurve =
        AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private readonly Dictionary<GameObject, Vector3> originalScales = new();
    private readonly Dictionary<GameObject, Coroutine> transitions = new();

    private void Awake()
    {
        Register(playMenu);
        Register(hostCard);
        Register(hostScreen);
        Register(joinCard);
        Register(enterCodeScreen);
        Register(accountMenu);

        playButton?.onClick.AddListener(OpenPlayMenu);
        hostButton?.onClick.AddListener(OpenHostScreen);
        hostScreenCloseButton?.onClick.AddListener(CloseHostScreen);
        joinButton?.onClick.AddListener(OpenEnterCode);
        playMenuCloseButton?.onClick.AddListener(ClosePlayMenu);
        accountButton?.onClick.AddListener(OpenAccountMenu);
        accountMenuCloseButton?.onClick.AddListener(CloseAccountMenu);

        SetVisibleImmediately(playMenu, false);
        SetVisibleImmediately(hostScreen, false);
        SetVisibleImmediately(accountMenu, false);
        ShowLobbyChoicesImmediately();
    }

    private void OnDestroy()
    {
        playButton?.onClick.RemoveListener(OpenPlayMenu);
        hostButton?.onClick.RemoveListener(OpenHostScreen);
        hostScreenCloseButton?.onClick.RemoveListener(CloseHostScreen);
        joinButton?.onClick.RemoveListener(OpenEnterCode);
        playMenuCloseButton?.onClick.RemoveListener(ClosePlayMenu);
        accountButton?.onClick.RemoveListener(OpenAccountMenu);
        accountMenuCloseButton?.onClick.RemoveListener(CloseAccountMenu);
    }

    public void OpenPlayMenu()
    {
        SetVisibleImmediately(hostScreen, false);
        ShowLobbyChoicesImmediately();
        Transition(playMenu, true);
    }

    public void OpenHostScreen()
    {
        Transition(playMenu, false, ShowLobbyChoicesImmediately);
        Transition(hostScreen, true);
    }

    public void CloseHostScreen()
    {
        Transition(hostScreen, false, OpenPlayMenu);
    }

    public void OpenEnterCode()
    {
        Transition(hostCard, false);
        Transition(joinCard, false);
        Transition(enterCodeScreen, true);
    }

    public void ClosePlayMenu()
    {
        Transition(playMenu, false, ShowLobbyChoicesImmediately);
    }

    public void OpenAccountMenu()
    {
        Transition(accountMenu, true);
    }

    public void CloseAccountMenu()
    {
        Transition(accountMenu, false);
    }

    private void ShowLobbyChoicesImmediately()
    {
        SetVisibleImmediately(hostCard, true);
        SetVisibleImmediately(joinCard, true);
        SetVisibleImmediately(enterCodeScreen, false);
    }

    private void Register(GameObject panel)
    {
        if (panel == null || originalScales.ContainsKey(panel))
            return;

        originalScales.Add(panel, panel.transform.localScale);
        GetCanvasGroup(panel);
    }

    private void SetVisibleImmediately(GameObject panel, bool visible)
    {
        if (panel == null)
            return;

        Register(panel);
        StopTransition(panel);

        CanvasGroup group = GetCanvasGroup(panel);
        panel.SetActive(visible);
        panel.transform.localScale = visible
            ? originalScales[panel]
            : originalScales[panel] * hiddenScale;
        group.alpha = visible ? 1f : 0f;
        group.interactable = visible;
        group.blocksRaycasts = visible;
    }

    private void Transition(GameObject panel, bool show, Action onComplete = null)
    {
        if (panel == null)
        {
            onComplete?.Invoke();
            return;
        }

        Register(panel);
        StopTransition(panel);

        CanvasGroup group = GetCanvasGroup(panel);
        if (show && !panel.activeSelf)
        {
            panel.SetActive(true);
            panel.transform.localScale = originalScales[panel] * hiddenScale;
            group.alpha = 0f;
        }

        if (!panel.activeInHierarchy)
        {
            onComplete?.Invoke();
            return;
        }

        transitions[panel] = StartCoroutine(Animate(panel, group, show, onComplete));
    }

    private IEnumerator Animate(
        GameObject panel,
        CanvasGroup group,
        bool show,
        Action onComplete)
    {
        group.interactable = false;
        group.blocksRaycasts = false;

        float startAlpha = group.alpha;
        float endAlpha = show ? 1f : 0f;
        Vector3 startScale = panel.transform.localScale;
        Vector3 endScale = originalScales[panel] * (show ? 1f : hiddenScale);
        float elapsed = 0f;

        while (elapsed < transitionDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / transitionDuration);
            float easedProgress = transitionCurve.Evaluate(progress);

            group.alpha = Mathf.LerpUnclamped(startAlpha, endAlpha, easedProgress);
            panel.transform.localScale = Vector3.LerpUnclamped(
                startScale,
                endScale,
                easedProgress);

            yield return null;
        }

        group.alpha = endAlpha;
        panel.transform.localScale = endScale;

        if (show)
        {
            group.interactable = true;
            group.blocksRaycasts = true;
        }
        else
        {
            panel.SetActive(false);
        }

        transitions.Remove(panel);
        onComplete?.Invoke();
    }

    private void StopTransition(GameObject panel)
    {
        if (!transitions.TryGetValue(panel, out Coroutine transition))
            return;

        StopCoroutine(transition);
        transitions.Remove(panel);
    }

    private static CanvasGroup GetCanvasGroup(GameObject panel)
    {
        CanvasGroup group = panel.GetComponent<CanvasGroup>();
        return group != null ? group : panel.AddComponent<CanvasGroup>();
    }
}
