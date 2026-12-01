using UnityEngine;

public class MinimapToggleController : MonoBehaviour
{
    [SerializeField] private GameObject minimapPanel;
    [SerializeField] private GameTimeManager gameTimeManager;

    private void Awake()
    {
        minimapPanel.SetActive(false);
    }

    private void Update()
    {
        if (!IsAvailable())
        {
            if (minimapPanel.activeSelf)
                minimapPanel.SetActive(false);
            return;
        }

        if (InputManager.mapPressed)
            minimapPanel.SetActive(!minimapPanel.activeSelf);
    }

    private bool IsAvailable()
    {
        
            
        if (gameTimeManager == null || !gameTimeManager.IsSpawned)
            return false;

        switch (gameTimeManager.currentPhase.Value)
        {
            case GameTimeManager.PhaseDay1Field:
            case GameTimeManager.PhaseDay2Field:
            case GameTimeManager.PhaseDay3Field:
            case GameTimeManager.PhaseDay4Final:
                return true;
            default:
                return false;
        }
    }
}