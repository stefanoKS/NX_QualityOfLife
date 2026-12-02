# NX Quality of Life

**From 3D references to repeatable seal-section drawings.**  
**3Dの参照形状から、繰り返し作成するシール断面図へ。**

[English](#english) · [日本語](#japanese) · [Installation / 導入](docs/INSTALLATION.md) · [Command guide / 操作ガイド](docs/COMMAND_GUIDE.md)

![Five-step workflow with manual grouping between journals / ジャーナル間で手動グループ化する5段階の流れ](docs/assets/workflow-overview.svg)

*Workflow illustration, not an NX screenshot. The commands do not automatically hand results to the next command.*  
*処理の模式図です。NXの実画面ではありません。次のコマンドへ結果を自動で受け渡す機能はありません。*

<a id="english"></a>
## English

Commands 1-1 through 1-5 take composite curves through to section drawings. Use 1-6 in Modeling to keep a local piece of each sheet or solid around every selected datum CSYS.

**1-7 Ordered STEP Export** runs independently. Keep the [journal](NX_Actions/1-7_OrderedStepExport.vb) and its [NX dialog layout](NX_Actions/1-7_OrderedStepExport.dlx) together. Play the journal, enter a prefix such as `DoorSeal`, and choose an output folder. For separate weatherstrip sections, set **Pick type** to **Bodies and CSYS** (or **Solid bodies** for bodies alone) and select the local body, faces, curves, points or Datum CSYS for the first file. **Next** queues that group and clears the picks in the same collector. The journal enforces the same **Pick type** for every group until you change it. Changing it removes incompatible picks from the current group. For example, the first section becomes `DoorSeal_1.stp` and the second becomes `DoorSeal_2.stp`. The list shows each filename, pick count and object types. **OK** includes the current picks and exports all groups. **Cancel** discards the batch. To export an entire component or the output of a parent feature, choose **Geometry, whole components and parent features**.

### Start here

1. On [this repository](https://github.com/stefanoKS/NX_QualityOfLife), select **Code → Download ZIP** and extract it.
2. Keep the extracted folder in a stable location, for example `C:\NX_Tools\NX_QualityOfLife\`.
3. Open a suitable work part in **Modeling**. Follow the [input checklist](docs/COMMAND_GUIDE.md#preparation-en), then test one journal with **Tools → Journal → Play** (labels depend on release/role).
4. Follow the [illustrated installation guide](docs/INSTALLATION.md#english) to assign each `.vb` journal and its supplied `.bmp` to a ribbon button. **No compiling, Python, icon conversion, or Git knowledge is needed.**
5. Work through the [weatherstrip tutorial](docs/COMMAND_GUIDE.md#tutorial-en), organizing the output features into groups between commands.

### Tools

| Icon | Tool | Result / guide |
|---|---|---|
| <img src="NX_Actions/1-1_CirclesFromCompositeGroups.png" width="48" alt="1-1 circle icon"> | **1-1 Create Circles** | [Three associative samples per eligible Composite Curve → a full circle](docs/COMMAND_GUIDE.md#command-11-en) |
| <img src="NX_Actions/1-2_ArcCenterPoints_Associative.png" width="48" alt="1-2 center point icon"> | **1-2 Arc Centers** | [Arcs/circles → associative center-point features](docs/COMMAND_GUIDE.md#command-12-en) |
| <img src="NX_Actions/1-3_SplineThroughGroupPoints.png" width="48" alt="1-3 spline icon"> | **1-3 Create Spline** | [Four or more ordered points → one open degree-3 spline](docs/COMMAND_GUIDE.md#command-13-en) |
| <img src="NX_Actions/1-4_CoordinateSystems_PointSplineSurface.png" width="48" alt="1-4 coordinate system icon"> | **1-4 Create CSYS** | [Points + spline + surface → associative Datum CSYS](docs/COMMAND_GUIDE.md#command-14-en) |
| <img src="NX_Actions/1-5_Drafting.png" width="48" alt="1-5 batch section icon"> | **1-5 Batch Sections** | [Bodies + Datum CSYS → bounded intersection curves and 1:1 drawing views](docs/COMMAND_GUIDE.md#command-15-en) |
| <img src="NX_Actions/1-6_CropBodiesAtCSYS.png" width="48" alt="sphere crop icon"> | **1-6 Crop Bodies at CSYS** | [Keep local sheet or solid bodies inside a sphere at each CSYS](docs/COMMAND_GUIDE.md#command-16-en) |
| <img src="NX_Actions/1-7_OrderedStepExport.png" width="48" alt="grouped STEP export"> | **1-7 Ordered STEP Export** | [Group geometry and coordinate systems in numbered STEP files](NX_Actions/1-7_OrderedStepExport.vb) |

### Environment and verification

- **Windows + an existing Siemens NX installation with journal support** are required. The first four source headers target **NX 2306**; 1-5 and 1-6 target **NX 2406**. This is not a promise of compatibility across releases.
- 1-6 was tested in NX 2406 at 30 door-panel locations with 80 mm and 120 mm cutters. See the [command guide](docs/COMMAND_GUIDE.md#command-16-en) for the spherical crop and box fallback, and the [compatibility table](docs/INSTALLATION.md#requirements-en) for the other commands.
- 1-5 must start on the **displayed millimeter work part in Modeling**; it enters Drafting itself. It creates curves, **not** Boolean-cropped source bodies, automatic hatching, or DWG/DXF exports.
- [Testing/](Testing/) contains **optional experiments**, not installation requirements. The [separate refresh journal](docs/COMMAND_GUIDE.md#updates-en) is an optional troubleshooting tool.
- All new illustrations are labeled schematics. See [real screenshots still needed](docs/assets/SCREENSHOTS_NEEDED.md).

<a id="japanese"></a>
## 日本語

1-1〜1-5は複合曲線から断面図を作成する一連のコマンドです。1-6はモデリングで使用し、各データム座標系の周囲にあるシートまたはソリッドの一部を切り出します。

**1-7 STEP連番出力**は単独で使用できます。[ジャーナル](NX_Actions/1-7_OrderedStepExport.vb)と[ダイアログ定義](NX_Actions/1-7_OrderedStepExport.dlx)を同じフォルダに置いてください。ジャーナルを再生して接頭辞（例：`DoorSeal`）と出力フォルダを指定します。断面ごとに出力する場合は、**Pick type** で **Bodies and CSYS**（ソリッドのみなら **Solid bodies**）を選び、その断面のボディ、面、曲線、点、データム座標系などを選択します。**Next** を押すとその組が一覧に加わり、タイプフィルタを維持したまま選択内容がクリアされます。**Pick type** を変更すると、現在の組から対象外の要素だけが外れます。最初の断面は `DoorSeal_1.stp`、次の断面は `DoorSeal_2.stp` になります。一覧にはファイル名、選択数、要素の種類が表示されます。**OK** で最後の選択を含む全組を出力し、**Cancel** で一括出力を取り消します。コンポーネント全体や親フィーチャの形状を出力する場合は **Geometry, whole components and parent features** を選んでください。

### はじめに

1. [このリポジトリ](https://github.com/stefanoKS/NX_QualityOfLife)で **Code → Download ZIP** を選び、ZIPを展開します。
2. 例：`C:\NX_Tools\NX_QualityOfLife\` のように、変更しない場所へ保存します。
3. **モデリング**で適切な作業パートを開きます。[入力の準備](docs/COMMAND_GUIDE.md#preparation-ja)を確認し、**ツール → ジャーナル → 再生**で1つのジャーナルをテストします（表示名はバージョン・ロールにより異なります）。
4. [図解付き導入ガイド](docs/INSTALLATION.md#japanese)に従い、各`.vb`と配布済みの`.bmp`をリボンボタンに登録します。**コンパイル、Python、アイコン変換、Gitの知識は不要です。**
5. [ウェザーストリップの操作例](docs/COMMAND_GUIDE.md#tutorial-ja)に沿って進め、各コマンドの実行後に結果のフィーチャをグループ化します。

### ツール

| アイコン | 推奨ボタン名 | 結果・操作方法 |
|---|---|---|
| <img src="NX_Actions/1-1_CirclesFromCompositeGroups.png" width="48" alt="1-1 円のアイコン"> | **1-1 Create Circles** | [対象の複合曲線から関連付けされた3点を求め、真円を作成](docs/COMMAND_GUIDE.md#command-11-ja) |
| <img src="NX_Actions/1-2_ArcCenterPoints_Associative.png" width="48" alt="1-2 中心点のアイコン"> | **1-2 Arc Centers** | [円弧・円から関連付け中心点フィーチャを作成](docs/COMMAND_GUIDE.md#command-12-ja) |
| <img src="NX_Actions/1-3_SplineThroughGroupPoints.png" width="48" alt="1-3 スプラインのアイコン"> | **1-3 Create Spline** | [順序付けされた4点以上から非閉鎖の3次スプラインを1本作成](docs/COMMAND_GUIDE.md#command-13-ja) |
| <img src="NX_Actions/1-4_CoordinateSystems_PointSplineSurface.png" width="48" alt="1-4 座標系のアイコン"> | **1-4 Create CSYS** | [点＋スプライン＋面から関連付けデータム座標系を作成](docs/COMMAND_GUIDE.md#command-14-ja) |
| <img src="NX_Actions/1-5_Drafting.png" width="48" alt="1-5 断面のアイコン"> | **1-5 Batch Sections** | [ボディ＋データム座標系から有界交線と1:1の図面ビューを作成](docs/COMMAND_GUIDE.md#command-15-ja) |
| <img src="NX_Actions/1-6_CropBodiesAtCSYS.png" width="48" alt="ボディ切り出しのアイコン"> | **1-6 Crop Bodies at CSYS** | [各データム座標系を中心とする球内のシート・ソリッドを切り出す](docs/COMMAND_GUIDE.md#command-16-ja) |
| <img src="NX_Actions/1-7_OrderedStepExport.png" width="48" alt="STEP連番出力"> | **1-7 Ordered STEP Export** | [形状と座標系を組ごとにSTEPファイルへ出力](NX_Actions/1-7_OrderedStepExport.vb) |

### 使用環境と検証状況

- **Windowsと、ジャーナルを実行できる既存のSiemens NX環境**が必要です。1-1〜1-4のソースには**NX 2306**、1-5と1-6には**NX 2406**の記載があります。全バージョンでの動作を保証するものではありません。
- 1-6はNX 2406でドアパネルの30か所を対象に、直径80 mmと120 mmで検証しました。球による切り出しと内接立方体を使う条件は[操作ガイド](docs/COMMAND_GUIDE.md#command-16-ja)、各コマンドの対象環境は[互換性の表](docs/INSTALLATION.md#requirements-ja)を参照してください。
- 1-5は**表示中のミリメートル単位の作業パートをモデリングで開いてから**実行します。その後、自動でドラフティングに移ります。作成対象は曲線であり、元ボディのブーリアン切取り、自動ハッチング、DWG/DXF自動出力は行いません。
- [Testing/](Testing/)は**任意の実験用ファイル**で、導入には不要です。[別の表示更新ジャーナル](docs/COMMAND_GUIDE.md#updates-ja)も、問題対処用の任意ツールです。
- 新しい図はすべて模式図と明記しています。[今後追加したい実画面](docs/assets/SCREENSHOTS_NEEDED.md)も参照してください。
