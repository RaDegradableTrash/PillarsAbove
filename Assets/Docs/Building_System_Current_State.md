# PillarsAbove 搭建系统当前实现说明

本文档记录当前工作区中搭建/地块/石柱相关代码的实际实现状态。它不是目标设计稿，也不代表当前实现已经正确。当前代码主要分布在：

- `Assets/Scripts/PillarsAbove/PillarGridGenerator.cs`
- `Assets/Scripts/BuildingTiles/BuildingTileV2Placement.cs`
- `Assets/Scripts/BuildingTiles/BuildingTileDefinition.cs`
- `Assets/Resources/BuildingTileCatalogV3.asset`
- `Assets/Prefabs/BuildingTilesV3/`

## 总体结构

当前搭建系统由四层组成：

1. 可点击/可悬停的逻辑表面
2. 玩家放置出来的 cell 记录
3. BuildingTiles 的 8 子块建模生成
4. 石柱初始格子的可见性和 BuildingTiles 生成

重要事实：

- 玩家放置的建筑 cell 会被拆成 8 个 octant。
- 石柱现在按实心 cell 图建模：每个 `PillarQuads` 顶部格子沿高度堆叠成 `pillar-cell:<quadIndex>:<band>`，每个实体 cell 再拆成 8 个 octant。
- 当前可见模型应由 `BuildingTilesV3` prefab 组成。
- 当前仍然存在用于点击和 hover 的过程 mesh，但石柱过程 mesh 的 `MeshRenderer.enabled = false`，主要作为 collider/射线检测表面使用。
- 建筑模式下，玩家放置 cell 的根对象是逻辑容器，只保留 `GeneratedPlacedCellSurface` 和 8 角点数据；可见部分来自 BuildingTiles，不再创建基础 cube mesh。

## 输入和交互

### 模式

`PillarGridGenerator` 中有两种放置模式：

- `Terrain`
- `Building`

UI 在 `OnGUI()` 中绘制，左下角显示当前模式。

### 鼠标输入

`Update()` 中会处理：

- 鼠标移动时更新 hover outline。
- 鼠标点击时调用 `PlaceCell()`。
- 删除输入时调用 `RemoveCell()`。

当前射线检测入口是：

```csharp
TryGetCurrentGridHit(out GridSurfaceHit gridHit)
TryGetGridHitFromRay(Ray ray, out GridSurfaceHit gridHit)
```

`GridSurfaceHit` 是当前 hover/place/remove 的核心结果，包含：

- 命中的 collider
- 命中的 mesh quad index
- 是否是石柱表面
- 是否是已放置 cell
- 命中的 4 个面角点
- 命中法线
- placement cell 的 8 角点
- placement identity

## Hover 提示框

hover 入口是：

```csharp
ShowActiveCellOutline(GridSurfaceHit hit)
BuildProjectedActiveCellOutlineMesh(hit)
```

当前逻辑大致是：

1. 对鼠标射线做检测。
2. 得到一个 `GridSurfaceHit`。
3. 根据命中的地块/石柱/已放置 cell 计算一个 outline mesh。
4. 用 `Active Grid Cell Projected Outline` GameObject 显示线框。

当前 outline 对象：

- `activeCellOutlineObject`
- `activeCellOutlineMesh`
- `activeCellOutlineMaterial`

当前风险：

- hover 仍依赖 `GridSurfaceHit` 和过程 mesh/collider。
- hover 的“投射到实体物块并沿面向内查找可连接区域”的逻辑，目前还没有稳定、完整地按需求落地。
- 当前 outline 和 BuildingTiles 的真实可见边界不是同一个数据源，仍可能出现提示框和实际建模不一致。

## 玩家放置 cell

放置入口：

```csharp
PlaceCell(GridSurfaceHit hit)
```

当前流程：

1. 计算 placement key。
2. 如果当前位置已有 cell，先 `RemoveCellByKey(placementKey)`。
3. 建筑模式生成一个逻辑 `GameObject`：

```csharp
Placed Building Cell
```

包含组件：

- `GeneratedPlacedCellSurface`

4. 建筑模式不再生成脱离 BuildingTiles 的外壳 mesh。
5. 已放置 cell 的检测走手写 raycast，使用 `GeneratedPlacedCellSurface.WorldCorners`，不是物理 collider。
6. 计算 `placedCellCorners`，即这个 cell 的 8 个世界角点。
7. 初始化 `GeneratedPlacedCellSurface`。
8. 调用：

```csharp
SpawnV2TileVisual(...)
```

最终进入：

```csharp
BuildingTileV2Placement.SpawnDeformedTile(...)
```

## 已放置 cell 的内部记录

`BuildingTileV2Placement` 内部维护：

```csharp
private static readonly Dictionary<string, CellRecord> cells
private static readonly Dictionary<string, int> cellFaceCount
private static readonly Dictionary<string, List<string>> cellFaceCells
```

`CellRecord` 当前包含：

- `WorldCorners`
- `Container`
- `Material`
- `HasPrimarySurfaceNormal`
- `PrimarySurfaceNormal`
- `HasVisualSignature`
- `VisualSignature`

当前已经没有顶点占用表。被删除的是类似“按共享顶点推断 octant 周围象限”的旧路径。

当前邻接判断只基于 face：

```csharp
FaceKey(worldCorners, faceIndex)
cellFaceCount[faceKey] >= 2
```

含义是：两个 cell 的某个完整 3D 面四个角点完全一致时，才认为共享面。

## 8 子块 BuildingTiles 生成

玩家放置和石柱初始格子当前都进入 face-based octant 逻辑。

关键函数：

```csharp
SpawnOctantsForCell(string cellKey)
TryGetCellOctantMask(...)
SelectTileForVisibleFaces(...)
SpawnOctantTile(...)
```

### octant 角点

每个 cell 有 8 个角点。`OctantUVW` 定义 8 个子块所在方向：

```csharp
0: (0,0,0)
1: (1,0,0)
2: (1,1,0)
3: (0,1,0)
4: (0,0,1)
5: (1,0,1)
6: (1,1,1)
7: (0,1,1)
```

### 面索引

当前 `Faces6` 顺序：

```csharp
PositiveX, NegativeX,
PositiveY, NegativeY,
PositiveZ, NegativeZ
```

`FaceCornerIndices` 指定每个 cell face 对应哪 4 个角点。

### 当前 mask 语义

当前 `TryGetCellOctantMask()` 为每个 octant 生成：

- `occupancyMask`
- `visibleExteriorFaces`
- `visibleExteriorFaceMask`

逻辑是：

1. 每个 octant 检查自己所在的 3 个 cell 边界方向。
2. 如果某个边界面被相邻实体 cell 覆盖，则不计为可见。
3. 如果某个边界面没有被覆盖，则加入：
   - `occupancyMask`
   - `visibleExteriorFaceMask`
   - `visibleExteriorFaces++`
4. 如果一个 octant 没有任何可见外部面，则不渲染。

当前选砖规则：

- 所有 octant 统一调用 `SelectTileForVisibleMask()`。
- 候选 prefab 必须刚好暴露目标 `visibleExteriorFaceMask`，不能多暴露其它正向外表面。
- 找不到合适 V3 prefab 时，该 octant 留空。

注意：这里仍然存在命名混乱，`TileSelection.OpenFaces`、`SelectTileForMask`、`occupancyMask` 等名字沿用了旧语义，实际现在更接近“需要覆盖/连接的 faces”。

## BuildingTiles prefab 选择

资源入口：

```csharp
Resources.Load<BuildingTileCatalog>("BuildingTileCatalogV3")
```

当前不再 fallback 到 `BuildingTileCatalogV2`。

### prefab 几何指标

`BuildingTileV2Placement` 会从 prefab 的 MeshFilter 计算：

- `Bounds`
- `TouchFaces`
- `SurfaceCoverage`
- `FaceSurfaceAreas`
- `SignedFaceSurfaceAreas`
- `SurfaceCentroids`

主要函数：

```csharp
GetPrefabReferenceMetrics(...)
BuildPrefabReferenceMetrics(...)
ReferenceTouchFaces(...)
SignedFaceSurfaceArea(...)
```

### 平面砖选择

Plane 不再走按名字硬选的特殊路径。

当前没有独立的 `SelectPlaneTile(...)` 主路径。单面 tile 也直接通过：

```csharp
SelectTileForVisibleMask(catalog, face, face, ...)
```

也就是说平面砖只是“刚好只有一个可见外侧 face 的普通 tile”。

### 角块 101-108 选择

之前实现曾经按：

```csharp
101 + octant
```

硬选 `V31_Cube_101` 到 `V31_Cube_108`。这个假设不可靠。

当前运行时已改为：

```csharp
TryScoreTileVisibleFaceFit(prefab, visibleExteriorFaces, visibleExteriorFaceCount, out score)
```

它会先生成 prefab 的 `PositiveSurfaceMask`，要求这个 mask 与目标 `visibleExteriorFaces` 刚好一致，再按目标面的正向面积打分。

当前风险：

- 这个还是几何面积筛选，不是完整的“6 面形状 + 切线吻合”规则。
- 还没有把每个 prefab 的 6 面边界曲线签名化。
- 因此只能减少明显反向/明显错面的情况，不能证明缝合一定正确。

## 石柱初始格子

石柱生成入口：

```csharp
BuildPillarMesh()
```

当前它会生成三个对象：

1. `Covered-Tile Pillar`
   - 有 MeshFilter/MeshRenderer/MeshCollider/GeneratedGridClickSurface
   - MeshRenderer 当前关闭
   - MeshCollider 仍用于点击、hover 和拆除初始石柱格子
2. `Covered-Tile Pillar BuildingTiles`
   - 存放可见 BuildingTiles prefab 实例
3. grid line / highlight line 对象
   - 当前默认隐藏

### 石柱过程 mesh

`BuildExtrudedPillarMesh()` 仍会生成完整石柱表面 mesh。

用途：

- collider
- mesh quad index 到 pillar cell key 的映射
- hover/remove 初始石柱格子

当前建筑放置已不再生成脱离 BuildingTiles 的外壳 mesh。地形模式仍会生成地形填充 mesh。

### 石柱可见性刷新

每次相机状态变化：

```csharp
UpdateVisiblePillarCells()
```

它会：

1. 根据相机 frustum 和背面剔除判断哪些石柱格子可见。
2. 调用 `RequestVisiblePillarBuildingTileRebuild(camera)`。
3. 收集可见 cell request。
4. 对比 `visiblePillarBuildingTileCellSignatures`。
5. 只重建新增或签名变化的 cell。
6. 移除不再需要显示的 cell。

当前符合“不要重新渲染所有地块，而是只改变需要改变的方块”的方向，但仍未完整验证。

### 石柱 solid cell 角点

当前石柱每个 cell 会通过：

```csharp
BuildPillarSolidCellCorners(quad, band)
```

从 `PillarQuads[quadIndex]` 和高度层生成 8 个角点：

- 水平四角使用统一的 `MapWaterVertex(...)`，保证相邻 quad 的共享顶点重合。
- 垂直方向按 `pillarVerticalBands` 分层。
- key 为 `pillar-cell:<quadIndex>:<band>`。

也就是说石柱被视作由实体 cell 堆叠成的巨大建筑块，不再用 side/top 薄片作为 BuildingTiles 输入。

### 石柱 context

当前 `RebuildPillarBuildingTileContext()` 会把所有未拆除石柱实体格子加入：

```csharp
pillarBuildingTileContext.AddCell(key, corners)
```

相邻实体 cell 通过 `FaceKey(...)` 判断共享面。`FaceKey(...)` 不只使用四角点，而是对面上四条边做均分采样并比较采样点 key。

当前风险：

- 当前只做面边界采样等价判断，还没有把每个 prefab 的切线/边界曲线签名化。
- 如果 V3 资源本身的某个 face 没有可匹配 prefab，运行时会留空，而不是 fallback。

## 初始石柱格子的拆除

拆除入口：

```csharp
RemoveCell(GridSurfaceHit hit)
TryRemoveInitialPillarCell(hit)
```

当前逻辑：

- 如果 hit 是石柱且不是玩家已放置 cell，则尝试按 mesh quad index 找 pillar cell key。
- 将 key 加入 `removedPillarBuildingTileCells`。
- 如果该 cell 当前在 `visiblePillarBuildingTileCells`，销毁对应 BuildingTiles GameObject。
- 触发可见 cell 刷新。

当前风险：

- 拆除仍依赖过程 mesh 的 `meshQuadIndex` 作为入口，但会映射到实体 `pillar-cell:<quadIndex>:<band>`。
- 如果用于 collider 的过程 mesh 和 BuildingTiles 视觉不同步，拆除位置可能和视觉不一致。

## 已放置 cell 的拆除

已放置 cell 拆除入口：

```csharp
RemoveCellByKey(key)
BuildingTileV2Placement.RemoveCell(key)
```

当前流程：

1. 从 `placedCells` / `placedCellSurfaces` 移除。
2. 销毁 runtime GameObject。
3. 通知 `BuildingTileV2Placement` 移除 cell。
4. 重新评估相邻 cell 的 BuildingTiles。

## 当前顶点/边缘系统状态

当前 `BuildingTileV2Placement` 中，原本类似下面的顶点占用数据已被删除：

- `cellVertexCells`
- `vertexCells`
- `TryGetVertexOccupancyMask`
- `TryGetIsolatedVertexOccupancyMask`
- `TryGetContextVertexOccupancyMask`
- `TryGetSurfaceOccupancyMask`

删除后的结果：

- 目前 BuildingTiles 主逻辑看 face 邻接、forced shared faces，以及 face 边缘采样 signature。
- 不再从共享顶点推断角落处多个 cell 的组合关系。
- 这会让逻辑更简单，但也丢失了“边缘/顶点处不同格子如何连续”的信息。

最新调整：

- `FaceKey()` 不再只比较一个面的 4 个角点。
- 它会对面上的 4 条边分别平均分成 4 段，收集每条边上的分界点，再用这些点形成 face signature。
- 这个实现仍只是 cell 邻接层面的边界采样，不是完整的 BuildingTile prefab 边界曲线/切线匹配。

用户提到的“边缘的顶点系统”如果是指用于判断边缘线、切线和跨格缝合的系统，那么当前实现确实不完整：当前代码没有一个正式的数据结构保存边缘曲线、顶点连接图、切线签名、相邻边匹配状态。

## V3-only 和 Legacy 规则

当前运行时加载规则已改为只加载：

```csharp
Resources.Load<BuildingTileCatalog>("BuildingTileCatalogV3")
```

不再 fallback 到 `BuildingTileCatalogV2`。

`BuildingTileDefinition` 现在包含：

```csharp
Legacy
```

当前资源标记：

- `Assets/Prefabs/BuildingTilesV2/*.prefab`：`legacy: 1`
- `Assets/Prefabs/BuildingTilesV3/*.prefab`：`legacy: 0`

Catalog 的 `Definitions()` 枚举会跳过 Legacy prefab。`BuildingTileV2Placement` 的运行时选择也会跳过 Legacy prefab。

如果 V3 catalog 中找不到可用 tile，当前逻辑会空置该 octant，不再生成 V2/V1 fallback，也不再生成红色 cube 作为视觉占位。

## Plane 与 Tile 的当前统一规则

当前不再把 Plane 当成独立类别来走特殊主路径。

当前含义是：

- Plane 也是普通 tile。
- 它只是刚好只覆盖目标正方体空间的一个朝外面。
- 选砖统一由 `SelectTileForVisibleMask()` 根据可见外侧 face mask 对所有非 Legacy V3 prefab 打分。

旧的 `SelectPlaneTile()` 特殊入口已经删除。

## Octant Mask 当前语义

`TryGetCellOctantMask()` 已从旧的“3 个内部面 + 3 个外部面”语义调整为：

- 只输出当前 octant 需要显示/覆盖的 cell 边界面。
- 被相邻 cell 或 support surface 覆盖的面不会输出。
- 内部切分面不再加入 tile 选择规则。

也就是说，当前 mask 不再表达“octant 内部连接面”，只表达“这个 octant 对外应该显现哪些面”。

## 当前实现的主要问题

1. 选砖仍不是完整 tile rules。

当前只用 bounds、接触面、正向面积、薄轴和可见 face mask 来选 prefab。它没有真正比较每个 BuildingTile 六个面的形状曲线，也没有比较边界切线。

2. 石柱 context 的 forced shared faces 是补丁式逻辑。

它能表达某些面被遮挡/相邻，但不能证明上下行、左右行、顶部和侧面之间的边界曲线吻合。

3. hover outline 和 BuildingTiles 视觉不是同源。

hover 仍走过程 mesh 和投射 outline；视觉走 BuildingTiles prefab。二者可能不同步。

4. 石柱仍存在过程 mesh。

虽然不可见，但仍存在 MeshCollider 和 MeshFilter。这对点击有用，但不满足严格的“整个石柱只由 BuildingTiles 驱动”的目标。

5. 诊断系统不完整。

当前缺 tile 时会生成红色 cube diagnostic。但还没有：

- 用颜色标出具体失败边。
- 用颜色标出切线不吻合的边。
- 输出哪个 face/edge signature 失败。

6. 顶点/边缘连续性系统当前缺失。

当前只保存 face count，没有保存 edge graph。对于 Townscaper 类搭建，边/点的规则应当是一等数据。

## 建议的下一步重做方向

如果按用户目标重新做，建议不要继续在当前 `SelectTileForMask` 上叠补丁，而是拆出下面几层：

1. `BuildCell`

只表达一个完整格子：

- key
- 8 corners
- 6 faces
- 12 edges
- 8 vertices
- support/contact face
- visible/occluded faces

2. `BuildGraph`

保存所有 cell 的邻接关系：

- face adjacency
- edge adjacency
- vertex adjacency
- support adjacency
- removed cells

3. `TileSignature`

从每个 BuildingTiles prefab 读取：

- 6 个面的面形状
- 12 条边的曲线/切线签名
- 面法线方向
- 是否可旋转/镜像
- 每个旋转下的签名

4. `TileRuleSolver`

对每个 cell 的 8 个 octant，基于目标 visible/occluded/contact/neighbor 状态选择 prefab。

5. `TileDiagnostics`

如果失败：

- 缺面规则：红色
- 法线反：黄色
- 边界曲线不吻合：蓝色/紫色边线
- 不存在对应 tile：红色块/文本日志

6. `PillarRenderer`

石柱本体只提供逻辑 cell graph 和 collider/raycast 代理，不再输出可见过程 mesh。

## 当前文档结论

当前实现已经尝试把石柱和玩家放置统一到 8 octant + BuildingTiles 的路径上，但它仍然不是完整的 Townscaper/Tiles 规则实现。最核心缺口是：没有正式的 edge/vertex/tangent signature 系统，因此“铺地砖逻辑”“上下行缝合”“101-108 该选哪一个”“石柱巨大搭建物化”都还不能被当前代码可靠证明。
