# Step 5.3 実装計画書

## ?? 現状分析

### ? 成功している部分
- **Step 5.1:** プロジェクト作成 ?
- **Step 5.2:** ViewModel実装 ?  
- **基本ウィンドウ表示:** ? 動作確認済み

### ? 課題
- **XAMLコンパイラエラー:** データバインディング構文の問題
- **WinUI 3 vs WPF:** XAML構文の違い

---

## ?? 根本原因

### エラー内容
```
XamlCompiler.exe error MSB3073
```

### 問題のXAML
```xml
<!-- ? エラーの原因 -->
<TextBlock>
    <Run Text="{Binding OverallProgress}"/><Run Text="%"/>
</TextBlock>
```

**理由:** WinUI 3では`Run`要素の`Text`プロパティにバインディングできない

### WinUI 3 vs WPF の違い

| 機能 | WPF | WinUI 3 |
|------|-----|---------|
| Run Text バインディング | ? 可能 | ? 不可 |
| Binding 構文 | `{Binding Path}` | `{x:Bind ViewModel.Path}` 推奨 |
| DataContext | 自動継承 | 明示的設定が必要 |
| コンパイル時チェック | なし | x:Bind で可能 |

---

## ? 解決策

### アプローチ 1: シンプルXAML + コードビハインド ? 推奨

**理由:**
1. 既にウィンドウ表示は成功している
2. データバインディングの問題を切り分けられる
3. 段階的に機能追加できる

**実装手順:**

#### Phase 1: 最小限のUI
```xml
<Window>
    <StackPanel Margin="20">
        <TextBlock Text="ArchiveOne - CD Ripper" FontSize="24"/>
        <Button x:Name="DetectDrivesButton" Content="Detect Drives"/>
        <ComboBox x:Name="DrivesComboBox"/>
        <Button x:Name="LoadDiscButton" Content="Load Disc"/>
        <ListView x:Name="TracksListView"/>
        <Button x:Name="StartRipButton" Content="Start Ripping"/>
        <TextBlock x:Name="StatusTextBlock"/>
    </StackPanel>
</Window>
```

#### Phase 2: コードビハインド
```csharp
public MainWindow(MainViewModel viewModel)
{
    ViewModel = viewModel;
    InitializeComponent();
    
    // 手動イベント接続
    DetectDrivesButton.Click += async (s, e) => 
        await ViewModel.LoadDrivesCommand.ExecuteAsync(null);
    
    LoadDiscButton.Click += async (s, e) =>
        await ViewModel.LoadDiscCommand.ExecuteAsync(null);
    
    StartRipButton.Click += async (s, e) =>
        await ViewModel.StartRipCommand.ExecuteAsync(null);
    
    // プロパティ変更監視
    ViewModel.PropertyChanged += ViewModel_PropertyChanged;
}

private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
{
    switch (e.PropertyName)
    {
        case nameof(ViewModel.StatusMessage):
            StatusTextBlock.Text = ViewModel.StatusMessage;
            break;
        case nameof(ViewModel.AvailableDrives):
            DrivesComboBox.ItemsSource = ViewModel.AvailableDrives;
            break;
        case nameof(ViewModel.Tracks):
            TracksListView.ItemsSource = ViewModel.Tracks;
            break;
    }
}
```

#### Phase 3: x:Bind への移行 (将来)
```xml
<Button Command="{x:Bind ViewModel.LoadDrivesCommand}"/>
<TextBlock Text="{x:Bind ViewModel.StatusMessage, Mode=OneWay}"/>
```

---

### アプローチ 2: x:Bind を最初から使用

**WinUI 3 推奨の方法:**

```xml
<Window x:Class="ArchiveOne.Presentation.MainWindow">
    <Grid>
        <TextBlock Text="{x:Bind ViewModel.StatusMessage, Mode=OneWay}"/>
        <Button Command="{x:Bind ViewModel.LoadDrivesCommand}"/>
    </Grid>
</Window>
```

**要件:**
- ViewModelをプロパティとして公開
- `Mode=OneWay` または `Mode=TwoWay` を明示
- コンパイル時に型チェック

---

## ?? 実装タイムライン

### 即時対応 (今日)

**Step 5.3-A: シンプルUI実装**
- [ ] MainWindow.xamlを最小限に修正
- [ ] x:Name でコントロールに名前付け
- [ ] データバインディングは一旦削除
- [ ] ビルド成功確認

**Step 5.3-B: コードビハインド実装**
- [ ] イベントハンドラー接続
- [ ] PropertyChanged 監視
- [ ] 手動UI更新
- [ ] 動作確認

### 短期対応 (1-2日)

**Step 5.3-C: データバインディング追加**
- [ ] x:Bind 構文の学習
- [ ] 段階的にバインディング追加
- [ ] 各機能の動作確認

### 中期対応 (Phase 5完了まで)

**Step 5.4: 統合とテスト**
- [ ] 全機能の統合
- [ ] 実機テスト
- [ ] Phase 5 完了

---

## ?? 参考リソース

### 公式ドキュメント
- [WinUI 3](https://learn.microsoft.com/windows/apps/winui/winui3/)
- [Windows App SDK](https://learn.microsoft.com/windows/apps/windows-app-sdk/)
- [x:Bind マークアップ拡張](https://learn.microsoft.com/windows/uwp/xaml-platform/x-bind-markup-extension)

### GitHub サンプル
- [WindowsAppSDK-Samples](https://github.com/microsoft/WindowsAppSDK-Samples)
- [WinUI-Gallery](https://github.com/Microsoft/WinUI-Gallery)

### WinUI 3 と WPF の違い
- [WinUI 3 への移行](https://learn.microsoft.com/windows/apps/desktop/modernize/desktop-to-uwp-migrate)

---

## ? 次のアクション

### 今すぐ実行

1. **MainWindow.xamlを簡素化**
   - Run要素を削除
   - x:Nameでコントロール識別
   - ビルド成功を優先

2. **コードビハインドで機能実装**
   - イベントハンドラー追加
   - ViewModelとの連携
   - 動作確認

3. **段階的なバインディング追加**
   - 動作確認後に追加
   - x:Bind 構文を使用

---

## ?? 期待される成果

### Step 5.3-A 完了時
- ? ビルド成功
- ? ウィンドウ表示
- ? ボタンクリック可能
- ? コンソールに動作ログ

### Step 5.3-B 完了時
- ? ドライブ検出動作
- ? ディスク読み込み動作
- ? トラックリスト表示
- ? リッピングシミュレーション動作

### Step 5.3-C 完了時
- ? データバインディング動作
- ? 双方向バインディング
- ? コレクションバインディング
- ? コマンドバインディング

---

**作成日:** 2025年1月  
**ステータス:** 計画策定完了  
**次のアクション:** Step 5.3-A 実装開始
