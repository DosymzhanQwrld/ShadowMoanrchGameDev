using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// Кнопка чуть увеличивается под курсором и «вдавливается» при нажатии. Работает и на паузе.
public class UIButtonFeel : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    bool hover, pressed;
    Button button;

    void Awake() => button = GetComponent<Button>();
    void OnDisable() { hover = pressed = false; transform.localScale = Vector3.one; }

    public void OnPointerEnter(PointerEventData e) => hover = true;
    public void OnPointerExit(PointerEventData e) { hover = false; pressed = false; }
    public void OnPointerDown(PointerEventData e) => pressed = true;
    public void OnPointerUp(PointerEventData e) => pressed = false;

    void Update()
    {
        bool active = !button || button.interactable;
        float want = !active ? 1f : pressed ? 0.95f : hover ? 1.05f : 1f;
        float s = Mathf.MoveTowards(transform.localScale.x, want, Time.unscaledDeltaTime * 0.8f);
        transform.localScale = new Vector3(s, s, 1f);
    }
}
