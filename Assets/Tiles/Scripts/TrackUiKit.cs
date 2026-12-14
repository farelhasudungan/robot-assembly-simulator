using System;
using UnityEngine;
using UnityEngine.UIElements;

// Colours and small builders shared by the line follower screens (track editor, popups, run HUD), which
// are made in code on top of the workshop's UI document. Colours follow WorkshopTheme.uss.
public static class TrackUiKit
{
    public static readonly Color Scrim = new Color32(30, 35, 44, 225);
    public static readonly Color Panel = new Color32(30, 35, 44, 220);
    public static readonly Color Paper = new Color32(250, 244, 232, 255);
    public static readonly Color PaperHover = new Color32(239, 229, 210, 255);
    public static readonly Color Ink = new Color32(42, 49, 61, 255);
    public static readonly Color InkSoft = new Color32(79, 89, 105, 255);
    public static readonly Color Amber = new Color32(240, 180, 41, 255);
    public static readonly Color AmberHover = new Color32(245, 195, 75, 255);
    public static readonly Color Blue = new Color32(43, 140, 255, 255);
    public static readonly Color BlueSoft = new Color32(220, 235, 255, 255);
    public static readonly Color Sage = new Color32(63, 168, 107, 255);
    public static readonly Color SageHover = new Color32(76, 186, 122, 255);
    public static readonly Color Danger = new Color32(217, 83, 79, 255);

    public static Label Text(string text, float size, Color color, bool bold = true)
    {
        var label = new Label(text);
        label.style.color = color;
        label.style.fontSize = size;
        label.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
        return label;
    }

    // A flat button made from a label, so the workshop theme's Button styles don't apply to it.
    public static Label Button(string text, Color background, Color hover, Color textColor, float size, Action onClick)
    {
        Label button = Text(text, size, textColor);
        button.style.backgroundColor = background;
        button.style.unityTextAlign = TextAnchor.MiddleCenter;
        button.style.paddingLeft = 22;
        button.style.paddingRight = 22;
        button.style.paddingTop = 12;
        button.style.paddingBottom = 12;
        SetRadius(button, 12f);
        button.RegisterCallback<PointerEnterEvent>(evt => button.style.backgroundColor = hover);
        button.RegisterCallback<PointerLeaveEvent>(evt => button.style.backgroundColor = background);
        button.RegisterCallback<ClickEvent>(evt =>
        {
            evt.StopPropagation();
            if (onClick != null) onClick();
        });
        return button;
    }

    public static void Fill(VisualElement element)
    {
        element.style.position = Position.Absolute;
        element.style.left = 0;
        element.style.top = 0;
        element.style.right = 0;
        element.style.bottom = 0;
    }

    public static void SetBorder(VisualElement element, float width, Color color)
    {
        element.style.borderLeftWidth = width;
        element.style.borderRightWidth = width;
        element.style.borderTopWidth = width;
        element.style.borderBottomWidth = width;
        element.style.borderLeftColor = color;
        element.style.borderRightColor = color;
        element.style.borderTopColor = color;
        element.style.borderBottomColor = color;
    }

    public static void SetRadius(VisualElement element, float radius)
    {
        element.style.borderTopLeftRadius = radius;
        element.style.borderTopRightRadius = radius;
        element.style.borderBottomLeftRadius = radius;
        element.style.borderBottomRightRadius = radius;
    }

    public static void SetPadding(VisualElement element, float horizontal, float vertical)
    {
        element.style.paddingLeft = horizontal;
        element.style.paddingRight = horizontal;
        element.style.paddingTop = vertical;
        element.style.paddingBottom = vertical;
    }
}
