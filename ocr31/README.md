# 图片转 Excel 跨平台离线版 3.1

[下载单个 HTML 文件](https://github.com/Y1sC8l/Y1sC8l/releases/download/v3.1/ImageToExcel-3.1.html)　·　[下载程序压缩包](https://github.com/Y1sC8l/Y1sC8l/releases/download/v3.1/ImageToExcel-3.1.zip)　·　[下载离线测试记录](https://github.com/Y1sC8l/Y1sC8l/releases/download/v3.1/Offline-Test-Report-3.1.zip)

## 使用

1. 将下载的 HTML 文件保存到电脑。如果下载了 ZIP，请先解压。
2. 双击 HTML 文件，或右键选择较新的桌面版 Chrome、Edge、Chromium 或 Firefox。需要浏览器允许本地脚本和 WebAssembly。
3. 选择图片，或按 Ctrl+V 粘贴截图。点“替换图片”可直接换图，点“清空图片”或按 Ctrl+N 可清空当前结果。
4. 核对行列和黄色提示。点“待核对”跳到需要检查的位置，双击单元格可以修改。
5. 确认文件名，点“导出 Excel”。浏览器可能弹出保存窗口，也可能直接保存到下载目录。

程序、字典、模型及兼容运行组件都在同一个文件中。下载完成后，打开文件、识别和导出均可离线进行。转换后的文件不依赖本程序，可用支持 XLSX 的办公软件查看。

## 适用范围

优先使用完整的原始截图。压缩、反光、遮挡、手写和模糊的照片可能漏字或分错行列。出现“补全分隔线”时建议核对分隔位置。可以用“调整行列”手工增删或移动分隔线，用“校正”调整斜拍照片的四个角。

3.1 会结合行距和文字分布推断漏线，过滤缺少连续笔画的弱噪点，参照字形复核数字，并对不确定的短词换不同尺寸再读。提示只用于辅助核对。金额、日期、编号和重复内容仍需查看原图。对纯文本编号可勾选“全按文本”。

云端验证使用 Ubuntu 24.04 上的无头浏览器。没有在银河麒麟、统信 UOS 或 Windows 实机上进行本次测试。浏览器版本、处理器和单位安全策略都会影响能否运行。

## 测试方法

压缩包中的[测试记录](https://github.com/Y1sC8l/Y1sC8l/actions/runs/52140765451)对应较早的 3.1 候选版，14 张图共 1,164 个非空单元格，其中 1,160 个完整匹配。之后改过分格和短词复核，发行文件未完整复测。

测试样本全部为虚构数据。浏览器在仅保留回环接口的网络命名空间内启动，配置为离线，直接打开本地 HTML。程序通过正常导入界面识别图片。测试脚本使用浏览器下载保存工作簿，逐坐标比较内容、数字显示格式和合并范围。程序无法读取测试脚本保存的标准答案。

测试记录包含参考表、图片、导出工作簿及差异清单。请解压后打开“离线测试报告.html”。缩放图和拍照模拟图也有相同的源表。样本成绩无法预测任意新图片的准确率。

## 构建和组件

`prepare.py` 从已校验的公共发行包读取模型及运行时，转换 ONNX 算子和输出，再将组件写入单个 HTML 文件。构建和安装测试工具需要联网。图像转换时不需要 Python 或额外组件。

- [PP-OCRv4 / PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR) 和 [RapidOCR](https://github.com/RapidAI/RapidOCR) 的模型来自 [rapidocr-onnxruntime 1.4.4](https://pypi.org/project/rapidocr-onnxruntime/1.4.4/)。
- [ONNX Runtime Web 1.18.0](https://github.com/microsoft/onnxruntime/tree/v1.18.0) 使用单线程 WebAssembly。
- 组件许可和第三方声明可在程序的“开源组件与许可”中查看。
- `cloud.sh` 是针对临时 Ubuntu 构建环境的脚本，会安装浏览器测试和办公软件相关依赖。普通用户直接下载应用文件即可。
