# ClamshellWatcher

macOS のクラムシェルモードのように、**外部ディスプレイが接続されている間だけ**「電源に接続時、カバーを閉じたときの動作」を「何もしない」にする常駐アプリです。外部ディスプレイが外れたら、**利用者がもともと設定していた動作（既存の設定）**に戻します。

あわせて、**つないでいるモニターに合わせて NumLock を切り替える**こともできます（既定では何も切り替えません。設定ウィンドウで設定します）。

- 常駐（`ClamshellWatcher.exe`）はウィンドウもトレイアイコンも持たず、裏で動きます
- 状態の確認と設定は、**設定ウィンドウ**（`ClamshellWatcher.Settings.exe`、スタートメニューの「ClamshellWatcher」）で行います
- 知らせることがあるとき（権限が足りずに設定を変えられない、休止状態にできなかった など）だけ、Windows のトースト通知を出します

## 操作

| 操作 | スタートメニュー | コマンド |
|---|---|---|
| 状態を見る・設定を変える | 「ClamshellWatcher」（設定ウィンドウ。常駐が止まっていれば起動します） | `ClamshellWatcher.Settings.exe` |
| 状態を通知で見る | タスクバーのアイコンを右クリック →「状態を通知」 | `ClamshellWatcher.exe --status` |
| 一時停止する / 再開する | タスクバーのアイコンを右クリック →「一時停止」/「再開」（今の状態に合わせてどちらかが出ます）、または設定ウィンドウの「一時停止」 | `ClamshellWatcher.exe --pause` / `--resume`（切り替えは `--toggle`） |
| 設定ウィンドウを開く | タスクバーのアイコンを右クリック →「設定を開く」 | `ClamshellWatcher.Settings.exe` |
| 蓋の設定を戻して終了する | 設定ウィンドウの「ClamshellWatcher を終了する」 | `ClamshellWatcher.exe --exit` |

一時停止すると、蓋の設定と NumLock の切り替えをまとめて止め、蓋の設定は既存の設定に戻します。一時停止の状態は再起動しても保たれます。設定ウィンドウでは、蓋と NumLock を機能ごとに有効・無効にもできます。

> Windows 11 のクイック設定パネルには、サードパーティのアプリが項目を追加する公開 API がありません。そのため、切り替えは設定ウィンドウ・タスクバーのジャンプリスト・コマンドで行います。

## 設定ウィンドウ

ModernFlyouts・TouchKeyboard の設定画面と同じく、左の分類でページを切り替えます。

| ページ | 内容 |
|---|---|
| 全般 | 状態（外部ディスプレイ・電源とカバー）、一時停止、蓋の設定・NumLock の有効・無効（スイッチ。カードを押すとそのページへ）、動作設定（起動時に実行・言語・ClamshellWatcher を終了する）、すべての設定をデフォルトにリセット |
| 蓋の設定 | 蓋の設定を切り替える（有効・無効）、電源接続時にカバーを閉じたときの動作、既存の設定、外部ディスプレイ、電源とカバー |
| NumLock | NumLock を切り替える（有効・無効）、今の NumLock とどの設定に従ったか、既定値（つないでいるとき・いないとき）、今つながっているモニター（今使われる設定・組み合わせ・モニター単体）、登録済みの設定（つないでいないものも変更・削除できます） |
| バージョン情報（下） | 版、ログフォルダを開く、設定の保存場所を開く |

ClamshellWatcher が動いていないときは、どのページの上にも「起動する」ボタン付きの知らせが出ます。設定は変えるとすぐに保存され、常駐に反映されます。

- **起動時に実行**: サインイン時に起動するタスク（タスク スケジューラの `ClamshellWatcher`）を有効・無効にします。タスクの変更には管理者の権限が要るため、管理者として動いている常駐が行います
- **言語**: システムの既定値・English・日本語。通知とジャンプリストはすぐに、設定ウィンドウは開き直すと切り替わります（ページ上の「開き直す」ボタン）
- **リセット**: 蓋・NumLock の設定と、登録したモニターの設定を消して最初の状態に戻し、一時停止も解除します

## 多言語対応

ModernFlyouts と同じ 30 言語に対応しています（英語・英語 (英国)・アフリカーンス語・アラビア語・デンマーク語・ドイツ語・ギリシャ語・スペイン語・ペルシア語・フランス語・ヘブライ語・ヒンディー語・ハンガリー語・インドネシア語・アイスランド語・イタリア語・日本語・韓国語・マレー語・ノルウェー語・オランダ語・ポーランド語・ポルトガル語・ロシア語・スウェーデン語・トルコ語・ウクライナ語・ベトナム語・中国語 (簡体字)・中国語 (繁体字)）。

文言はすべて `src/ClamshellWatcher.Common/Resources/` の resx にあります。`Strings.resx` が英語（既定。対応していない言語のときもこれを使います）で、ほかは `Strings.<言語>.resx` です。地域付きの言語は親の言語の訳を使います（en-GB → 英語、da-DK → `da`、zh-CN → `zh-Hans`、zh-TW → `zh-Hant`）。アラビア語・ヘブライ語・ペルシア語では、設定ウィンドウを右から左に並べます。

言語を足すときは `Strings.<言語>.resx` を作り、`Localization.SupportedCultures` に加えます。文言を足すときは、すべての resx に同じキーを足してください（足りないキーは英語で表示されます）。ログは開発者向けのため日本語のままです。

## 必要なもの

- Windows 10 2004（19041）以降 / Windows 11、x64 または arm64
- 配布先の端末に .NET や Windows App SDK を入れる必要はありません（自己完結で同梱しています）
- 常駐は UI フレームワークを使いません。WinUI 3 を使うのは設定ウィンドウだけで、開いている間しか読み込まれません

ビルドする端末には次が必要です。

- .NET 10 SDK
- MSI を作る場合のみ: WiX Toolset（`dotnet tool install --global wix`）と、`installer` フォルダで一度 `wix extension add WixToolset.Util.wixext/7.0.0`

## ビルド

```bash
dotnet build ClamshellWatcher.slnx -c Release -p:Platform=x64
```

arm64 向けは `-p:Platform=arm64` にします。常駐と設定ウィンドウは、同じ `artifacts\bin\<Platform>\Release\` に出力されます（互いを起動し合い、.NET のランタイムも共有するため）。

### MSI（インストーラー）を作る

```bash
powershell -ExecutionPolicy Bypass -File installer/build-msi.ps1 -Arch x64
```

`installer\ClamshellWatcher-<版>-<Arch>.msi` ができます。`-Arch` を省略すると、ビルドする端末の OS に合わせます。版は csproj の `<Version>` から取ります。

MSI の中身は `dotnet build` の出力です。前のビルドの残りが紛れ込まないよう、スクリプトはビルドの前に出力フォルダを空にします。そのため、その出力の常駐や設定ウィンドウが動いていると失敗します。先に閉じてください（常駐は `--exit` で終了できます）。

MSI の大きさは約 72MB です。設定ウィンドウのために Windows App SDK を同梱しているためです。

### アイコンを作り直す

アイコン（`assets\AppIcon.ico`）は、スクリプトで描いて作っています。図柄を変えるときはスクリプトを直して、もう一度実行します。

```bash
powershell -ExecutionPolicy Bypass -File tools/make-icon.ps1 -Preview icon-preview.png
```

`-Preview` を付けると、全サイズを明るい背景と暗い背景に並べた確認用の画像も書き出します。

ジャンプリストのタスクのアイコン（`assets\Tasks\Light\`・`Dark\`）は、Windows 11 の Segoe Fluent Icons の記号（一時停止 E769・再開 E768・状態 E946・設定 E713）をそのまま .ico にしたものです。ジャンプリストにはフォントの文字を直接指定できないため、次のスクリプトで描いておきます。記号は単色なので、タスクバーのライト用（黒）とダーク用（白）の 2 組を作り、常駐が Windows の表示に合わせて使い分けます（切り替えたときは登録し直します）。

```bash
powershell -ExecutionPolicy Bypass -File tools/make-task-icons.ps1 -Preview task-icons-preview.png
```

- **図柄**: 右奥に明るく光る外部モニター、左手前に画面の消えたノート PC。「ノート PC は使わずに、外部モニターで作業する」ことを明るさの対比で表しています
- **描き方**: Windows 11 のアプリアイコン（Fluent Design）に合わせています。正面から見た平らな形の重なりで、遠近や実物の細部は描きません。画面には Windows 11 の壁紙のような光の弧（bloom）を入れています
- **サイズ**: 16〜256 の 10 サイズを入れます

## インストール

### MSI でインストールする（他の端末に配るとき）

MSI をダブルクリックします。次のことが行われます。

- `C:\Program Files\ClamshellWatcher` に配置し、スタートメニューに「ClamshellWatcher」（設定ウィンドウ）を登録します
- `C:\ProgramData\ClamshellWatcher` を作ります（`state.json`・`settings.json`・`status.json` の置き場所。昇格せずに動く設定ウィンドウからも書けるよう、Users に変更の権限を付けます）
- サインイン時に起動するタスク `ClamshellWatcher` を登録します（任意のユーザー、最上位の特権、バッテリー駆動でも止めない、実行時間無制限）
- その場で起動します（次からはサインインのたびに起動します）

MSI は署名していないため、他の端末では SmartScreen の警告が出ることがあります（「詳細情報」→「実行」で続行できます）。

### 開発中のビルドを Program Files に配置する

MSI を作らずに、ビルドしたものをインストールした状態で試せます（TouchKeyboard の `install-dev.ps1` と同じ使い方）。管理者の PowerShell で実行します。

```bash
powershell -ExecutionPolicy Bypass -File tools/install-dev.ps1 -Build
```

- 動作中の常駐を `--exit` で終了させ（蓋の設定は既存の設定に戻ります）、設定ウィンドウも閉じます
- ビルド結果を `C:\Program Files\ClamshellWatcher` に配置し、MSI と同じタスクを登録して、タスク経由で起動します
- 既定は Debug ビルドです。`-Configuration Release`・`-Arch arm64` で変えられます。`-Build` を付けないと、既存のビルド結果をそのまま配置します。`-NoLaunch` で起動を省けます
- MSI でインストール済みなら、同じフォルダーに上書きします（あとで MSI をアンインストールすると一緒に消えます）

### スクリプトで登録する（手動配置）

管理者の PowerShell で実行します。

```bash
powershell -ExecutionPolicy Bypass -File install.ps1
```

`-ExePath` を省略すると、上のビルドの出力を登録します。MSI と同じタスク定義（`installer\ClamshellWatcher.task.xml`）を、実行ファイルの場所だけ差し替えて登録します。

## アンインストール

- **MSI でインストールした場合**: 「設定 > アプリ > インストールされているアプリ」から ClamshellWatcher をアンインストールします。動作中の常駐と設定ウィンドウを止め、蓋の設定を既存の設定に戻してから、タスクとファイルを削除します。
- **スクリプトで登録した場合**: 管理者の PowerShell で `uninstall.ps1` を実行します。常駐に終了を求め（終わらなければ強制終了）、蓋の設定を戻してからタスクを削除します。

どちらの場合も、`C:\ProgramData\ClamshellWatcher` の中身（`state.json`・`settings.json`・`status.json`）と各ユーザーのログは残ります。入れ直したときに設定を引き継ぐためです。不要なら手で削除してください。

NumLock は、アンインストールしたときの状態のまま残ります（元に戻す対象ではありません）。

## 動作の仕組み

```
OS の通知 ──▶ 500ms 待つ（デバウンス）──▶ 判定 ─┬─▶ powrprof で AC の LIDACTION を書く
                                              └─▶ 接続先が変わっていれば NumLock を切り替える
```

### 受け取る通知（ポーリングはしません）

| 何を | どうやって |
|---|---|
| 画面構成の変化 | `SystemEvents.DisplaySettingsChanged`、`WM_DISPLAYCHANGE` |
| モニターの抜き差し | `RegisterDeviceNotification(GUID_DEVINTERFACE_MONITOR)` → `WM_DEVICECHANGE` |
| 電源（AC / DC） | `RegisterPowerSettingNotification(GUID_ACDC_POWER_SOURCE)` → `PBT_POWERSETTINGCHANGE` |
| カバーの開閉 | `RegisterPowerSettingNotification(GUID_LIDSWITCH_STATE_CHANGE)` |
| 電源プランの切り替え | `RegisterPowerSettingNotification(GUID_ACTIVE_POWERSCHEME)` |
| スリープからの復帰 | `PBT_APMRESUMEAUTOMATIC` |
| ロック解除・サインイン | `WTSRegisterSessionNotification` → `WM_WTSSESSION_CHANGE`（NumLock を合わせ直すため） |
| 設定の変更 | 設定ウィンドウからの指示（`ReloadSettings`） |

通知は短い間に続けて届くので、最後の通知から 500ms 待ってから判定します。

### 外部ディスプレイの判定

`QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS)` でアクティブなパスを取り、出力方式（`outputTechnology`）が内蔵パネルを表す `INTERNAL`・`DISPLAYPORT_EMBEDDED`・`UDI_EMBEDDED` 以外のものが 1 つでもあれば「外部ディスプレイあり」とします。

各パスについて `DisplayConfigGetDeviceInfo(DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME)` でモニターの名前とデバイスパスも取り、NumLock の接続先の判定に使います。表示元の位置が (0, 0) のものをメインディスプレイとします。構成が変わるたびに、各パスの出力方式とモニターをログに残します。

### 蓋の設定の切り替え

- 外部ディスプレイあり → AC の LIDACTION を **0（何もしない）**にします
- 外部ディスプレイなし、判定できなかった、一時停止中、設定で蓋の機能を無効にしている → **既存の設定**に戻します
- 書き込みは `PowerGetActiveScheme` → `PowerWriteACValueIndex(GUID_SYSTEM_BUTTON_SUBGROUP, GUID_LIDCLOSE_ACTION)` → `PowerSetActiveScheme` で行います。`powercfg.exe` は起動しません
- **DC（バッテリー）側の設定には一切書き込みません**。今の値と同じなら書き込みません

### 既存の設定（baseline）の記録

`C:\ProgramData\ClamshellWatcher\state.json` に、**電源プランごと**に次の 2 つを記録します。

- `baseline`: 利用者が設定していた AC の LIDACTION
- `overridden`: このアプリが 0 を書いて上書き中かどうか

0 を書く直前に `overridden=true` を、元に戻した直後に `false` を保存します。アプリが強制終了されても、次の起動時かアンインストール時にこの記録から元に戻します。

上書きしていないときに設定が変わっていれば、利用者が変えたものとして baseline を更新します。上書き中に 0 以外へ変えられた場合も、その値を新しい baseline にします。

### 蓋を閉じたまま外部ディスプレイが外れたとき

Windows は蓋を閉じた瞬間にしか蓋の動作を行いません。そこで、蓋が閉じたまま外部ディスプレイが外れたときは、**Windows が蓋を閉じたときに行うはずの動作**をこのアプリが代わりに行います。電源が DC のときは DC の設定（読むだけ）に、それ以外のときは AC の既存の設定に従います。

| 設定 | 行う動作 |
|---|---|
| 何もしない | 何もしません |
| スリープ | `SetSuspendState(FALSE)`。失敗したら画面を消して Modern Standby に入るのを待ち、30 秒たっても状態が変わらなければ休止状態にします |
| 休止状態 | `SetSuspendState(TRUE)` |
| シャットダウン | 未保存の作業を失うおそれがあるため**行いません**（通知だけ出します） |

`SetSuspendState` を呼ぶ前に `SeShutdownPrivilege` を有効にします。また、Windows 自身がすでに眠らせていた場合に二重に動かないよう、2 つの時計（`GetTickCount64` と `QueryUnbiasedInterruptTime`）のずれで「待っている間に眠っていたか」を確かめます。

### NumLock の切り替え

**接続先**は、表示中の外部モニターの組み合わせです（蓋の設定と同じ判定から取ります）。モニターはデバイスパスで見分け、見つからなければ型番（例: `DEL426A`）で見分けます。

どの設定に従うかは、次の順に探します。

| 状況 | 従う設定 |
|---|---|
| 外部モニターをつないでいない | 「つないでいないとき」の設定（ON / OFF / 変えない / 接続前に戻す） |
| つないでいる | 1. 今の**組み合わせ**の設定 → 2. **モニター単体**の設定（メインディスプレイを優先し、あとは表示経路の順） → 3. 「つないでいるとき」の既定値 |

NumLock を切り替えるのは、次のときだけです。判定のたびに合わせると、自分で NumLock キーを押しても次の判定で戻されてしまうためです。

- 接続先が変わったとき
- 起動・スリープからの復帰・ロック解除・サインインのとき（BIOS や Windows が NumLock を戻していることがあるため）
- 設定を変えたとき・一時停止から再開したとき

切り替えは、今の状態（`GetKeyState`）が違うときだけ、NumLock キーを押したことにして（`SendInput`）行います。「接続前に戻す」は、外部モニターをつなぐ直前の状態を覚えておき、外したときにその状態に戻します（起動したときにすでにつないでいた場合は分からないので、変えません）。

### 終了時

`--exit`、サインアウト・シャットダウン、異常終了のいずれでも、蓋の設定を既存の設定に戻します。

## ファイルの場所

| 内容 | 場所 |
|---|---|
| 本体（MSI） | `C:\Program Files\ClamshellWatcher` |
| 既存の設定の記録・一時停止 | `C:\ProgramData\ClamshellWatcher\state.json`（端末全体で 1 つ。常駐が書く） |
| 設定（機能ごとのスイッチ・NumLock） | `C:\ProgramData\ClamshellWatcher\settings.json`（設定ウィンドウが書く） |
| 今の状態 | `C:\ProgramData\ClamshellWatcher\status.json`（常駐が書き、設定ウィンドウが読む） |
| ログ | `%LOCALAPPDATA%\ClamshellWatcher\logs\yyyy-MM-dd.log`（ユーザーごと。状態の変化と API のエラーのみ） |
| ログ（アンインストール時の `--restore`） | `C:\Windows\System32\config\systemprofile\AppData\Local\ClamshellWatcher\logs` |

## 動作の確認と、設定を手で戻す方法

今の蓋の設定は次のコマンドで確認できます。LIDACTION は非表示の設定なので、`/q` では表示されません。必ず `/qh` を使ってください。

```bash
powercfg /qh SCHEME_CURRENT SUB_BUTTONS LIDACTION
```

出力の末尾にある「現在の AC 電源設定のインデックス」がこのアプリの書き換える値です（0=何もしない、1=スリープ、2=休止状態、3=シャットダウン）。「現在の DC 電源設定のインデックス」は変わりません。

アプリが異常な状態で止まり「何もしない」のまま残った場合は、`ClamshellWatcher.exe --restore` で記録した設定に戻せます。手で戻す場合は次のようにします（例はスリープ = 1 に戻す場合）。

```bash
powercfg /setacvalueindex SCHEME_CURRENT SUB_BUTTONS LIDACTION 1
```

```bash
powercfg /setactive SCHEME_CURRENT
```

## 他の端末で使うときの注意

- **Modern Standby の端末**（`powercfg /a` で「スタンバイ (S0 低電力アイドル)」と出る端末）では、`SetSuspendState(FALSE)` が失敗することがあります。その場合は上の表のとおり、画面オフ → 休止状態の順に進みます
- **S3 スリープの端末**では、`SetSuspendState(FALSE)` でそのままスリープします
- **休止状態を無効にしている端末**では休止状態にできません。そのときは通知を出します
- **蓋のない端末**（デスクトップ PC、蓋として扱われないキーボードカバーのタブレットなど）では、蓋の状態がずっと「不明」になります。蓋を閉じたときの代わりの動作は一切行いません
- **管理者でないユーザー**: 書き込みが拒否されたときは通知を 1 回だけ出します。`--status` の通知にも「権限不足で変更できません」と出ます。手元の端末では昇格していない状態でも書き込めましたが、端末のポリシーによっては拒否されることがあります
- **複数のユーザー**: 蓋の設定は端末全体の設定なので、ユーザーを切り替えても同時に動くのは 1 つだけです（`Global\` の Mutex）

## 既知の制限

- グループポリシーで蓋の動作が固定されていると、変更が効きません
- 仮想ディスプレイ（Indirect Display、Miracast など）も外部ディスプレイとして扱います
- 起動直後、蓋の状態の通知が届くまでは蓋の状態が「不明」です（Learn に「蓋デバイスと現在状態が分かるまで呼ばれない」とあります）
- 外部ディスプレイの接続中に、利用者が蓋の設定を「何もしない」に変えても、アプリが書いた値と区別できません。外したときは、変える前の設定に戻ります
- アプリが強制終了されると、次に起動するかアンインストールするまで「何もしない」のまま残ります
- 未署名なので、配布先で SmartScreen の警告が出ることがあります
- NumLock は、ロック画面や UAC の確認画面が出ている間は切り替えられません。ロックが解除されたときに合わせ直します
- モニターのデバイスパスは、つなぐポートやドックが変わると変わることがあります。その場合は型番で見分けるので、同じ型番のモニターを使い分けている場合は区別できません
- 映していないモニター（「1 のみに表示する」など）は接続先に数えません。電源を切ると接続が切れたように振る舞うモニターは、電源を切った時点で「外れた」とみなします

### 実機で確認が必要な点（TODO）

- `GUID_ACTIVE_POWERSCHEME` の通知が届くか。届かなくても、判定のたびにアクティブな電源プランを読み直すので動作は保たれます
- トースト通知が出るか。特に `install.ps1` で配置した場合（スタートメニューのショートカットが無く、レジストリに登録した AppUserModelID だけが頼りになる）と、管理者として動いている場合
- NumLock の状態を `GetKeyState` で正しく読めるか（キーボード入力を受けないスレッドから読むため）。食い違うと、切り替えたあとの確認でログに「期待は〜」と出ます
- Thunderbolt ドック経由のモニターで、抜き差しのたびにデバイスパスが変わらないか

## 構成

```
ClamshellWatcher.slnx
install.ps1 / uninstall.ps1        手動配置・開発用のタスク登録と解除
assets/AppIcon.ico                 アプリのアイコン（tools/make-icon.ps1 で作る）
assets/Tasks/Light|Dark/*.ico      ジャンプリストのタスクのアイコン（tools/make-task-icons.ps1 で作る）
tools/
  install-dev.ps1                  ビルド結果を Program Files に配置して起動する（開発用）
  make-icon.ps1                    アイコンを描いて AppIcon.ico を作る
  make-task-icons.ps1              Segoe Fluent Icons からタスクのアイコンを作る
installer/
  ClamshellWatcher.wxs             MSI の定義
  ClamshellWatcher.task.xml        タスクの定義（MSI と install.ps1 で共通。UTF-16）
  build-msi.ps1 / generate-files.ps1
src/
  Directory.Build.props            2 つの exe の出力先を artifacts\bin\<Platform>\<Configuration>\ にそろえる
  ClamshellWatcher/                常駐
    Program.cs                     入口（コマンド引数と --restore の処理）
    ClamshellApp.cs                常駐の本体（Win32 のメッセージループ、ウィンドウなし）
    Core/                          判定（ClamshellController）、NumLock（NumLockController）、
                                   通知の受け口（SystemWatcher）、LIDACTION の読み書き、baseline の記録、
                                   スリープ、トースト通知（Notifier）
    Interop/                       P/Invoke（各 GUID・定数・構造体に Microsoft Learn の出典を記載）
  ClamshellWatcher.Settings/       設定ウィンドウ（WinUI 3、Mica、CommunityToolkit の SettingsControls）
  ClamshellWatcher.Common/         両方が使うもの: ログ、外部ディスプレイ・モニターの判定、
                                   コマンドのやりとり（AppCommand）、設定と NumLock の探し方、状態ファイル、
                                   ジャンプリスト、文言（Resources/Strings*.resx）と言語の切り替え（Localization）
```

## ライセンス

[GNU Lesser General Public License v2.1](LICENSE)
