# Danmu Vue Viewer & Recorder

## 1. 项目简介

这是一个用于 Bilibili 直播弹幕录制、回放和统计分析的前后端项目，解决直播弹幕数据采集、历史回看、场次管理和后台维护的问题。

## 2. 功能特性

- 直播弹幕录制与历史回放（多账号轮换 + 故障转移）
- 弹幕统计、营收统计、时间轴分析与关键词分析
- 虚拟滚动弹幕流：十万级弹幕 60fps，SC 双语合并与金额配色
- 多主播管理与历史场次筛选
- 点歌记录查询与后台维护
- B 站账户托管：多账号 Cookie 管理、TV 扫码登录、按房间分配
- 实时系统日志查看器：深色终端风格、SSE 流式推送、搜索与下载
- Admin 后台深色模式、更新日志管理
- 主播头像、封面、背景图管理

### 弹幕站主播主页

主播主页和列表共用粉色「弹幕站」标志。除专属主题外，页面按封面、背景、头像的顺序取色。没有可用颜色时使用品牌粉。开发环境配置 `VITE_COS_BASE_URL` 后，Vite 会为这些图片提供同源代理。

将鼠标悬停在右上角的主播名上，或点击该入口，即可滚动选择主播。在播主播排在前面，也可以按昵称或 UID 搜索。左栏用于选择场次，手机端使用场次下拉框。默认选中最新场次。正在直播的场次与已结束场次共用界面，主题图与相应场次项标明直播状态。页面按需读取记录，不会自动追加新弹幕。

默认视图从最后一页开始，支持拖动热度图、点击点歌记录、点击用户名或展开高级搜索。时间筛选使用相对开播时间，例如 `00:15:00`。点歌时间指用户发出请求的时间。

场次标题旁的「显示全场」仅将标题下方的概览切换为双栏列表，主题图、场次栏和标题保持原位。从开场按每批 5,000 条加载普通弹幕和付费互动。两个分栏独立滚动并可拖拽调整。手机端可点「双栏」同时查看两类消息。点击同一位置的「收起全场」返回概览。头像、粉丝牌、荣耀等级、表情和时间显示可从设置调整。

弹幕发送统计、营收统计和时间轴分布弹窗沿用所选主播的主题。导出或复制统计图片也会保留当前背景色。

场次明细按主播和开播时间归档到 SQLite 文件。读取路径及查询契约见[架构基线](./docs/架构基线与风险台账.md#21-前台主链路)。

## 3. 技术栈

- 前端：Vue 3、TypeScript、Vite、Pinia、Element Plus、ECharts
- 后端：.NET 10、ASP.NET Core、EF Core、Serilog
- 数据库：PostgreSQL 或 SQLite，弹幕明细采用独立 SQLite 场次库
- 其他：Microsoft Garnet、Docker、1Panel、GitHub Actions、腾讯云 COS/CDN

## 4. 快速开始

### 环境要求

- 前端：Node.js 18+、npm 9+
- 后端：.NET 10 SDK，默认本地使用 SQLite
- 其他：Microsoft Garnet（可选，用于缓存加速）

### 安装与运行

1. 克隆仓库

```bash
git clone https://github.com/sfqy211/danmu_vue
cd danmu_vue
```

2. 安装前端依赖

```bash
npm install
```

3. 在仓库根目录创建 `.env` 文件，可参考：`.env.example` 文件

4. 启动服务

**一键启动（推荐）**

双击运行 `start.ps1`，或在 PowerShell 中执行：

```powershell
.\start.ps1
```

此脚本会在独立的终端窗口中分别启动前端和后端服务。

**手动启动**

```bash
# 终端1 - 启动后端
npm run dev:server

# 终端2 - 启动前端
npm run dev
```

默认地址：

- 前端：`http://localhost:5200`
- 后端：`http://localhost:3001`

常用命令：

```bash
npm run dev        # 开发前端
npm run dev:all    # 同时开发前后端（同一终端）
npm run build      # 生产构建
npm run start      # 生产启动
```

更多部署与域名接入说明请查看：

- [docs/域名接入与部署指南.md](./docs/域名接入与部署指南.md)

## 5. 项目结构

```text
danmu_vue/
├── docs/          项目说明与部署文档
├── public/        前端静态资源
├── scripts/       构建辅助脚本
├── server/        数据目录与旧代码相关内容
├── server_net/    .NET 后端
├── src/           Vue 前端
├── Dockerfile     Docker 镜像构建文件
└── docker-compose.yml
```

## 6. 历史版本截图（主页改版前）

![展示主页](./public/展示主页.png)
![点歌历史](./public/点歌历史.png)

## 7. 其他

- 架构与风险说明：[docs/架构基线与风险台账.md](./docs/架构基线与风险台账.md)
- 协作约定：[AGENTS.md](./AGENTS.md)
- 作者：[sfqy211](https://github.com/sfqy211)
- 许可证：[MIT License](./LICENSE)
