# 小本子用的字型

這裡的字型檔都是按小本子會用到的字做的子集（`tools/build-notebook-fonts.py`），全部以 SIL Open Font License 1.1 發佈，
授權全文見同資料夾的 `OFL.txt`，也可以在 <https://openfontlicense.org/open-font-license-official-text/> 看到。
子集是 OFL 允許的修改版本。

## 繁體（預設）

DeskPet-Lite 新增。介面是繁體時用這一組。為了符合 OFL「修改版不能沿用保留字型名」的規定（內海字體、辰宇落雁體有聲明），
每一套的子集都改了字族名（Notebook … TC）。

| 檔案 | 字型 | 用在 | 著作權 |
|---|---|---|---|
| notebook-kai-tc.woff2 | 霞鶩文楷 TC（LXGW WenKai TC） | Claude | Copyright 2024 The LXGW WenKai Project Authors（<https://github.com/lxgw/LxgwWenkaiTC>） |
| notebook-round-tc.woff2 | jf open 粉圓（Huninn） | DeepSeek、豆包 | Copyright 2025 The Huninn Project Authors（<https://github.com/justfont/Huninn>） |
| notebook-sung-tc.woff2 | 昭源宋體（Chiron Sung HK），固定為 400 粗細 | GPT | Copyright 2025 The Chiron Sung HK Project Authors（<https://github.com/chiron-fonts/chiron-sung-hk>） |
| notebook-goround-tc.woff2 | 昭源甜圓（Chiron GoRound TC），固定為 900 粗細 | Gemini | Copyright 2025 The Chiron GoRound TC Project Authors（<https://github.com/chiron-fonts/chiron-go-round-tc>） |
| notebook-xiaolai-tc.woff2 | 小賴字體 Xiaolai（完整版，含繁體） | Kimi | Copyright 2020-2024 LXGW（<https://github.com/lxgw/kose-font>）；Copyright 2014 Nozomi Seto |
| notebook-hand-tc.woff2 | 內海字體 NaikaiFont（以瀨戶字體為基礎） | GLM | max32002（<https://github.com/max32002/naikaifont>）；Nozomi Seto |
| notebook-jason-tc.woff2 | 清松手寫體 1（JasonHandwriting1） | Grok | © Copyright 2020, Jason (Yu Ching Sung)（<https://github.com/jasonhandwriting/JasonHandwriting>） |
| notebook-luoyan-tc.woff2 | 辰宇落雁體（ChenYuluoyan） | 千問 | Copyright (c) 2022, Wang, Li-Yu & Liu, Wei-Chen（<https://github.com/Chenyu-otf/chenyuluoyan_thin>） |

## 简体模式

CrossPet 原本的字型。介面切到简体時用這一組。

| 檔案 | 字型 | 作者／來源 |
|---|---|---|
| notebook-kai.woff2 | 霞鹜文楷 LXGW WenKai 的子集，依 OFL 保留字型名的規定改名 Notebook Kai | LXGW，<https://github.com/lxgw/LxgwWenKai> |
| zcool-kuaile.woff2 | ZCOOL KuaiLe（站酷快乐体） | ZCOOL，<https://github.com/google/fonts/tree/main/ofl/zcoolkuaile> |
| zcool-xiaowei.woff2 | ZCOOL XiaoWei（站酷小薇体） | ZCOOL，<https://github.com/google/fonts/tree/main/ofl/zcoolxiaowei> |
| zcool-qingke-huangyou.woff2 | ZCOOL QingKe HuangYou（站酷庆科黄油体） | ZCOOL，<https://github.com/google/fonts/tree/main/ofl/zcoolqingkehuangyou> |
| ma-shan-zheng.woff2 | Ma Shan Zheng（马善政毛笔楷书） | Ma ShanZheng，<https://github.com/google/fonts/tree/main/ofl/mashanzheng> |
| long-cang.woff2 | Long Cang（龙藏体） | Chen Xiaomin，<https://github.com/google/fonts/tree/main/ofl/longcang> |
| zhi-mang-xing.woff2 | Zhi Mang Xing（钟齐志莽行书） | Zhong Qi，<https://github.com/google/fonts/tree/main/ofl/zhimangxing> |
| xiaolai.woff2 | 小赖字体 Xiaolai（基于濑户字体） | LXGW、Nozomi Seto，<https://github.com/lxgw/kose-font> |

霞鹜文楷聲明了保留字型名（霞鹜、霞鶩、落霞孤鹜、落霞孤鶩、LXGW），所以它的子集改名 Notebook Kai；其餘七款沒有保留字型名，沿用原名。
