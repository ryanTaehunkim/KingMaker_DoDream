using UnityEngine;

public class PhaseMinimapBlocker : MonoBehaviour, IMinimapBlocker
{
    [SerializeField] private GameTimeManager gameTimeManager;
    public bool IsBlocking
    {
        get
        {
            if (gameTimeManager == null || !gameTimeManager.IsSpawned) return true;


            switch (gameTimeManager.currentPhase.Value)
            {
                case GameTimeManager.PhaseDay1Field:
                case GameTimeManager.PhaseDay2Field:
                case GameTimeManager.PhaseDay3Field:
                case GameTimeManager.PhaseDay4Final:
                    return false;
                default:
                    return true;
            }

        }
    }
    
}
