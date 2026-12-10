# SVP-P05 · 发行准入审计

状态：BLOCKED（公开二进制分发）；允许 Windows CI 内部构建和验证，不上传 Runtime 二进制产物。

## 固定输入与发布来源

- CPython embedded x64 3.14.10：python.org，SHA256 90905e64a840557d8c1bc4f5b74db3d7ee85e3ffb217611cac1c7813acea4159。保留 PSF 及随包第三方许可。
- [VapourSynth R82](https://pypi.org/project/VapourSynth/82/)：PyPI provenance 对应 e0fadcc1c8977e99b11ce2e478996a867a939874，SHA256 dbde9930d4e85de4eb220e05a0314edb7469b9016c5c58a279844b90da4a32b1。LGPL-2.1-or-later；libp2p、zimg wrap 使用 HEAD，Vulkan-Headers / glslang 固定 tag。[Windows 构建](https://github.com/vapoursynth/vapoursynth/actions/runs/41343158393) job 124957284170 日志可读取，需进一步闭合内嵌依赖的对应源码、构建材料和许可。
- [BestSource 21.0](https://pypi.org/project/vapoursynth-bestsource/21.0/)：PyPI provenance 对应 14c91f9fa74705facb251519096dc1b74a8632fe，SHA256 f1003f5e610acc80ae1bd23752ba182455f807922c83db9958a299991f272ea4。[实际构建流程](https://github.com/vapoursynth/bestsource/blob/14c91f9fa74705facb251519096dc1b74a8632fe/.github/workflows/build.yml)：Windows wheel 为 CLANG64 静态链接版本，FFmpeg n9.0 启用 GPL 和 version3，包含多个解码依赖。仅附带 BestSource MIT 许可不足。多个源码 checkout 使用浮动 HEAD，MSYS2 包版本未锁定。原始 Windows job 95837402519 日志端点 HTTP 410，不能确证完整对应源码。
- Microsoft CRT：只允许复制符合再分发条款的实际所需 DLL，不复制 System32 文件。[DLL 再分发](https://learn.microsoft.com/en-us/cpp/windows/determining-which-dlls-to-redistribute)、[应用本地部署](https://learn.microsoft.com/en-us/cpp/windows/choosing-a-deployment-method)。显卡驱动／GPU ICD 不随 FGS 复制。

## 准入顺序

1. Windows CI 审计 PE 正常/延迟导入、实际模块加载路径、许可证文件及文件哈希、Runtime 大小；仅上传审计报告，不上传二进制。
2. 优先获取原 wheel 的完整对应源码和构建材料；无法核实时，按原版本与配置重新构建可追溯二进制，固定源码及依赖、附带对应源码和许可，再做生产验收。不将近似源码冒充对应源码。
3. 只复制确需且获准再分发的 x64 CRT，验证依赖闭合与干净 Windows。
4. 准入后接入正式 Windows release builder，完整 ZIP dry-run、双 UI、T600/4080 实机验收。未经授权不合并 master 或发布。

此记录不构成法律意见，也不代表当前二进制已满足再分发要求。

## P05b CRT 本地部署实验

P05a CI 48476904519 已通过：Runtime 151363884 bytes，正常/延迟导入中缺少 msvcp140.dll；实际 VSPipe 三个 VC CRT 均从 System32 加载。P05b 从 Windows runner 官方 Visual Studio REDIST x64 CRT 目录选择同版本的 msvcp140.dll / vcruntime140.dll / vcruntime140_1.dll，检查签名和版本，禁止降低 Python 自带 CRT 版本；分别放在 Python 和 VSPipe 的应用目录，记录版本和 SHA256，CI 断言真实 VSPipe 加载路径。仅内部验证，不复制 System32，不上传 Runtime；正式分发需确认适用 Microsoft 再分发授权并锁定 CRT 输入。

R21 GitHub release 只有 clang / MSVC 二进制 ZIP，R82 release 只有安装器／便携二进制；PyPI sdist 不能单独证明传递依赖对应源码。BestSource 原始构建 artifact 列表为空。尚未取得完整对应源码，不解除发行门禁。

P05b CI 48479505709（5193605e506d）已通过：三项 CRT 均为 14.52.37029.0，实际从 VSPipe 应用目录加载，外部 VC CRT 导入为零，运行环境 152894529 bytes。Windows 2022 的 REDIST 版本偏低，保护已验证拒绝降级；实验改用 Windows 2025 VS2026。

## P05c BestSource 同版本重建实验

锁定 R21、FFmpeg n9.0 tag 对应提交以及 davs2/nv-codec-headers/uavs3d/xevd/libp2p 的明确提交。后三者等 HEAD 依赖采用本轮新锁定版本，不声称是原始 wheel 版本。复用原 CLANG64 构建配置，不主动裁剪解码功能。首轮记录实际 MSYS2 包版本、源码快照、FFmpeg config、链接 map、二进制 SHA256 和真实解码/CPU 测试。尚未锁定全部 MSYS2 包或闭合对应源码；仅上传源码和审计材料，不上传 Runtime 或 DLL。通过后依据链接 map 闭合传递源码，再独立处理 R82。正式发行门禁仍保持。

## 开发与发行分离

P05b CI 48479505709 已通过，CRT 14.52.37029.0 从 VSPipe 目录真实加载。根据用户决定，源码及再分发审查单独保留，不阻塞 P06；测试覆盖包仅分发 FGS 自身 EXE 和构建脚本，使用者在本机直接从官方源取得固定依赖。正式发行门禁不变。

## P05c 重建进展

CI 48513685376（b77550e8f544）：固定源码 BestSource R21 及 FFmpeg、解码依赖编译成功；补入缺失的标准 `<vector>` 头文件，记录补丁。新 DLL 实际 BestSource 解码、中文及特殊字符目录迁移、SDR/HDR CPU 探测通过。最终审计失败原因已通过下载原始 artifact 16387763978 确认：LLD COFF map 只记录对象名，不包含静态库归属。改用 LLD --reproduce 记录实际链接输入（原始二进制 tar 仅留在 CI 临时目录，不上传），保守枚举全部 archive 输入，并解析 pacman 包归属与固定源码归属。仍需核实所有对应源码及许可，不等同发行准入。

## P05d 对应源码归档及 R82 重建

BestSource 重建 CI 48531355895（441928447170）全绿：49 项静态库输入，41 项归属 16 组 MSYS2 base/version，8 项归属固定源码，未识别 0。对应归档 artifact 16400421023 保留实际配置、源码、补丁、链接清单及 DLL 哈希。新 source-only CI 从该成功构建取得链接清单，按精确 base/version 下载 MSYS2 官方 .src.tar.zst 及签名（https://repo.msys2.org/mingw/sources/），核验签名、PKGBUILD、归档成员及 SHA256。不是重新编译，不将候选源码冒充原 PyPI wheel 对应源码。

R82：原 Windows 构建 2026-11-01 19:44 UTC；按构建时间查询 libp2p（869fa993）及 zimg（67e06032）候选提交，zimg gitlink 与原日志的 graphengine/googletest 完全匹配。glslang/Vulkan-Headers tag 已解析为具体 commit。原 HEAD 仍未确证，另行构建固定来源 R82，保留完整源码及子模块、原 Meson overlay、构建工具清单。仍须验证实际重建结果、许可证及合并后的 Runtime，不解除发行门禁。

## P05e R82 重建完成及对应源码封包验证

CI 48538790125（a58f1379c35c）全绿：保留 LLVM 23.1.7 固定 SHA256，使用 Python Zstandard 合法最大解压窗口及 tar data filter。R82 重建 wheel SHA256 `44f520706fd0b4fb6d13eef230ce530c165a8df842547f4718e64d93c16def85`；真实迁移、BestSource 解码、SDR/HDR CPU 探测通过。此前两个重建任务未上传二进制，不能将其审计结果直接套到另一次构建。新增同一 Windows runner 内重建 R82/BestSource、比对实际链接包对应签名源码、wheel/DLL 哈希、源码归档并封包的内部验证；最终 ZIP 验证来源、真实私有 Runtime 与 CRT。仍不允许公开上传或解除发行门禁，直到该封包与许可检查完成。

CI 48539942459：R82 与 BestSource 同一 runner 重建成功，签名源码 artifact 下载成功；对应关系失败为 MSYS2 sha256sum 二进制格式 `*dist/` 和 `*filename` 未处理。用真实已验收源码审计记录复核修复：所有源归档 SHA256 一致。另实际复核 R82 和 R21 固定源码许可文件，以及 16 个 MSYS2 源包内容（14 个上游 tarball，2 个含固定 Git 对象与 PKGBUILD）。加入同一构建的独立许可文件收集。门禁仍保持。

Microsoft VC Runtime: maintainer confirmed FGS is an independently developed personal MIT project and has read Visual Studio Community 2026 terms (2026-12-10). GitHub runner-images maintainers explicitly confirmed the Enterprise license supplied to hosted runners covers both public and private use without a personal separate license (https://github.com/actions/runner-images/issues/12945; see maintainer comment dated 2025-09-29, issue URL authoritative). Microsoft VS 2026 REDIST list permits unmodified non-preview files from VC\\redist subject to developer license conditions; end-user runtime terms remain separate from FGS MIT. Only the three already audited app-local DLLs from the official x64 REDIST folder, with valid Microsoft signatures and recorded hashes, are eligible. This is a documented engineering compliance decision, not an independent legal opinion; complete technical package verification still required.

P05e technical gate passed: Windows CI 48542752140 on c7e4513b19ca, both rebuilt wheels and exact signed source archives, collected licenses, actual local CRT and PE inventory, full extracted offline ZIP. Internal ZIP SHA256 b73faab395fad5c81be2a762cc075b48a124c8cb356d6cce82b2aef496466cf8. Formal release must verify its own rebuilt wheel/source correspondence and dependency audit before upload.
