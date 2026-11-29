using UnityEngine;
using UnityEngine.UI;
using System.Collections;
public class DamagedScreenEffect : MonoBehaviour
{
    public static DamagedScreenEffect Instance { get; private set; }
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    [SerializeField] private Image hurtScreenUI;
    [SerializeField] private float duration;
    private Coroutine routine;
    // Update is called once per frame
    private void Awake()
    {
        if(Instance != null &&Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        hurtScreenUI.color = new Color(1, 0, 0, 0);
    }
    public void PlayHurt()
    {
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(hurtSreenEffectCoroutine());
    }
    public void PlayDeath()
    {
        StartCoroutine(DeathScreenEffectCoroutine());
    }
    private IEnumerator hurtSreenEffectCoroutine()
    {
        hurtScreenUI.color = new Color(1, 0, 0, 0.4f);
        float t = 0;
        while (t < duration)
        {
            t += Time.deltaTime;
            float alpha = Mathf.Lerp(0.4f, 0f, t / duration);
            hurtScreenUI.color = new Color(1, 0, 0, alpha);
            yield return null;
        }
        hurtScreenUI.color = new Color(1, 0, 0, 0);
    }
    private IEnumerator DeathScreenEffectCoroutine()
    {
        hurtScreenUI.color = new Color(1, 0, 0, 0.0f);
        float t = 0;
        InputManager.DeactivatePlayerControls();
        while (t < duration)
        {
            t += Time.deltaTime;
            float alpha = Mathf.Lerp(0.0f, 0.7f, t / duration);
            hurtScreenUI.color = new Color(1, 0, 0, alpha);
            yield return null;
        }
        hurtScreenUI.color = new Color(1f, 0, 0, 0.7f);
        yield return new WaitForSeconds(1f);
        t = 0;

        while (t < duration)
        {
            t += Time.deltaTime;
            float alpha = Mathf.Lerp(0.7f, 0.0f, t / duration);
            hurtScreenUI.color = new Color(1, 0, 0, alpha);
            yield return null;
        }
        hurtScreenUI.color = new Color(1, 0, 0, 0);
        InputManager.ActivatePlayerControls();


    }
}
