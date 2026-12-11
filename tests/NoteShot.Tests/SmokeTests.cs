using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using Xunit;
using ZXing;

namespace NoteShot.Tests;

/// <summary>
/// NoteShot 初期基盤の動作確認を行うスモークテスト。
/// </summary>
public sealed class SmokeTests
{
    /// <summary>
    /// NoteShot アセンブリのバージョン情報が有効に設定されていることを検証する。
    /// </summary>
    [Fact]
    public void ApplicationAssembly_HasExpectedVersion()
    {
        Assembly assembly = typeof(App).Assembly;
        Version? version = assembly.GetName().Version;
        string? infoVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        Assert.NotNull(version);
        Assert.True(version > new Version(0, 0, 0, 0));
        Assert.False(string.IsNullOrWhiteSpace(infoVersion));
    }

    /// <summary>
    /// QRコード解析用ライブラリ（ZXing.Net）のリーダーを正常に生成できることを検証する。
    /// </summary>
    [Fact]
    public void QrReader_CanBeInstantiatedWithQrCodeFormat()
    {
        var reader = new BarcodeReaderGeneric
        {
            Options =
            {
                PossibleFormats = [BarcodeFormat.QR_CODE],
                TryHarder = true
            }
        };

        Assert.NotNull(reader);
        Assert.Contains(BarcodeFormat.QR_CODE, reader.Options.PossibleFormats);
    }

    /// <summary>
    /// CommunityToolkit.Mvvm の ObservableObject 型がテスト環境から利用可能であることを検証する。
    /// </summary>
    [Fact]
    public void CommunityToolkitMvvm_ObservableObjectIsAvailable()
    {
        Assert.True(typeof(ObservableObject).IsClass);
    }
}
