using System;
using Avalonia.Controls;

namespace SidereFlow.Desktop.Presentation.Types;

public abstract class DisposableUserControl : UserControl, IDisposable
{
    public abstract void Dispose();
}
