# 轻序内嵌字体

以下字体均采用 SIL Open Font License 1.1。每份字体的版权声明和许可全文保存在同名的 `.txt` 中，构建时一并嵌入应用。设置页用来源名称标识字形，修改过的字体使用独立的内部家族名。

| 来源 | 原版本 | 应用中的字体家族 | 许可 |
| --- | --- | --- | --- |
| [霞鹜文楷 Regular](https://github.com/lxgw/LxgwWenKai/releases/tag/v1.530) | 1.530 | QingXu Pen | [wenkai.txt](wenkai.txt) |
| [975 圆体 SC 400W](https://github.com/lxgw/975Yuan/releases/tag/26.07.26) | 26.07.26 | QingXu Round | [yuan.txt](yuan.txt) |
| [思源黑体 CN Regular](https://github.com/adobe-fonts/source-han-sans/tree/release/SubsetOTF/CN) | 2.005 | QingXu Sans | [sans.txt](sans.txt) |
| [思源宋体 CN Regular](https://github.com/adobe-fonts/source-han-serif/tree/release/SubsetOTF/CN) | 2.003 | QingXu Serif | [serif.txt](serif.txt) |
| [得意黑](https://github.com/atelier-anchor/smiley-sans/releases/tag/v2.0.1) | 2.0.1 | Smiley Sans Oblique | [smiley.txt](smiley.txt) |
| [马善政毛笔楷书](https://github.com/google/fonts/tree/main/ofl/mashanzheng) | 2.003 | Ma Shan Zheng | [mashanzheng.txt](mashanzheng.txt) |
| [站酷快乐体](https://github.com/google/fonts/tree/main/ofl/zcoolkuaile) | 2.001 | ZCOOL KuaiLe | [zcoolkuaile.txt](zcoolkuaile.txt) |
| [Caveat](https://github.com/google/fonts/tree/main/ofl/caveat) | 2.000 | QingXu Script | [caveat.txt](caveat.txt) |
| [Nunito](https://github.com/google/fonts/tree/main/ofl/nunito) | 3.602 | QingXu Soft | [nunito.txt](nunito.txt) |
| [Lora](https://github.com/google/fonts/tree/main/ofl/lora) | 3.008 | QingXu Book | [lora.txt](lora.txt) |

前四款用 fontTools 4.69.1 按原版手写与得意黑字符映射的并集制作子集，去除 hinting。未覆盖的字由系统字体补齐。得意黑、马善政毛笔楷书和站酷快乐体使用原版 TTF。为适配 .NET Framework 的 WPF，三款英文可变字体分别固定在 550、500 和 400 字重。
