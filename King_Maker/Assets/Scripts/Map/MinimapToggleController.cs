using UnityEngine;

public class MinimapToggleController : MonoBehaviour
{
    [SerializeField] private GameObject minimapPanel;
    private IMinimapBlocker[] blockers;

    private void Awake()
    {
        
        blockers = GetComponents<IMinimapBlocker>();

        minimapPanel.SetActive(false);
    }

    private void Update()
    {
        if (IsBlocked())
        {
            if (minimapPanel.activeSelf) minimapPanel.SetActive(false);
            return;
        }

        if (InputManager.mapPressed)
            minimapPanel.SetActive(!minimapPanel.activeSelf);
    }

    private bool IsBlocked()
    {
       foreach(IMinimapBlocker blocker in blockers)
       {
            if (blocker.IsBlocking) return true;
       }

        return false;
    }
}