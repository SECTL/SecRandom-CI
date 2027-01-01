// Adapted from SECTL/SecRandom, SecRandom.Core/Services/FloatingWindow/QuickDrawLongPressGesture.cs (GPL-3.0).
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;

namespace SecRandom4Ci.Floating;


/// <summary>快选面板的布局结果：面板尺寸、滑轨矩形、滑轨是否在球的左侧。</summary>
public readonly record struct QuickPickLayout(Size WindowSize, Rect PickerRect, bool PickerOnLeft);
