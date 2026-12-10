using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class SliderTextUpdater : MonoBehaviour
{
    [SerializeField] private Slider slider;
    [SerializeField] private TextMeshProUGUI valueText;
    [SerializeField] private GameObject soundParent; // Optional: defaults to this GameObject

    public float Value => slider != null ? slider.value : 1f;

    private void Start()
    {
        if (slider == null || valueText == null) return;

        if (soundParent == null) soundParent = gameObject;

        slider.onValueChanged.AddListener(OnSliderChanged);
        OnSliderChanged(slider.value);
    }

    private void OnSliderChanged(float value)
    {
        valueText.text = Mathf.RoundToInt(value * 100f).ToString();
        ApplyVolumes();
    }

    private void ApplyVolumes()
    {
        AudioSource[] sources = soundParent.GetComponentsInChildren<AudioSource>(true);

        foreach (AudioSource source in sources)
        {
            source.volume = GetCombinedVolume(source.transform);
        }
    }

    private static float GetCombinedVolume(Transform target)
    {
        float volume = 1f;
        foreach (SliderTextUpdater updater in target.GetComponentsInParent<SliderTextUpdater>(true))
        {
            volume *= updater.Value;
        }
        return volume;
    }
}