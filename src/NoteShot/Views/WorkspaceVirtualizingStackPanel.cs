using WpfVirtualizingStackPanel = System.Windows.Controls.VirtualizingStackPanel;

namespace NoteShot.Views;

/// <summary>
/// 仮想化リスト内の任意行インデックスを強制的に実体化およびスクロール表示できるようにする <see cref="WpfVirtualizingStackPanel"/> 拡張です。
/// </summary>
public sealed class WorkspaceVirtualizingStackPanel : WpfVirtualizingStackPanel
{
    /// <summary>
    /// 指定されたインデックスの行コンテナを表示領域内へスクロールします。
    /// </summary>
    /// <param name="index">表示対象とする 0 始まりの行インデックス。</param>
    public void ScrollIndexIntoView(int index)
    {
        if (index >= 0)
        {
            BringIndexIntoView(index);
        }
    }
}
