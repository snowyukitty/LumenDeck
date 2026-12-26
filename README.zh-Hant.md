# LumenDeck

[English](README.md) · [日本語](README.ja.md) · **繁體中文**

**右邊那台，是不是太亮了？**

LumenDeck 是免費的 Windows 小程式，給桌上不只一台螢幕的人。只要螢幕支援，亮度和對比都能調，
每台還能各自加一層暖色，全部在同一個視窗裡完成，也可以用命令列。

<p align="center">
  <a href="docs/assets/desk-glare.zh-Hant.png"><img src="docs/assets/desk-glare.zh-Hant.png" alt="LumenDeck 的視窗：畫出來的桌上有三台螢幕，蛾都圍著特別亮的那一台，旁邊有個「去去去」按鈕。右邊的繩子掛著白天、傍晚、夜晚、守夜燈四個標籤。" width="1000"></a>
</p>

這是 2.0.0 版的視窗，由程式自己畫出來，螢幕是虛構的。

**[下載 2.0.0](https://github.com/snowyukitty/LumenDeck/releases/download/v2.0.0/LumenDeck-2.0.0-win-x64.zip)**

## 能做什麼

- **把太亮的那台趕回來。** 哪台明顯比別人亮，蛾就往哪台聚。按一下「去去去」，就請它調到跟
  其他幾台差不多亮；同一個按鈕也能還原。
- **拉一下繩子。** 整桌螢幕一起從白天、傍晚走到夜晚，一起變暗、變暖。對齊的是估計的亮度，
  不是百分比數字。
- **守夜燈。** 只留一台，亮度 5% 以下，其他用全黑蓋住。原本的亮度會先記下來，結束時再請螢幕
  調回去。
- **直接抓住螢幕。** 往上拉變亮，往旁邊拉變暖。全部也都能用鍵盤操作。

[傍晚的樣子](docs/assets/desk-evening.zh-Hant.png)

## 先說清楚的事

- 外接螢幕的亮度靠 **DDC/CI** 調整。螢幕要支援，而且要在螢幕自己的選單裡打開。有些擴充座和
  KVM 切換器不會把要求傳過去。
- 暖色是 Windows 疊在畫面上的色調，螢幕自己的色彩設定沒有動。
- 亮度（尼特）是從設定值和面板資料推算的，不是量出來的。
- 守夜燈蓋黑的螢幕並沒有關掉電源，也不保證不會烙印。
- 檔案沒有數位簽章。Windows 可能會跳出警告；開著「智慧型應用程式控制」的電腦會打不開。

## 下載和詳細說明

[下載 2.0.0（ZIP）](https://github.com/snowyukitty/LumenDeck/releases/download/v2.0.0/LumenDeck-2.0.0-win-x64.zip) · 64 位元 Windows 10、11 · 程式碼採用 [MIT 授權](LICENSE)，圖畫和名字是 [Snowy 的作品](ARTWORK.md)

解壓縮之後打開 `LumenDeck.exe` 就好。已經在用 1.x 的話，先從時鐘旁的圖示選 **Exit** 結束舊版，
設定都會留著。

自行編譯、命令列用法和疑難排解請看[英文 README](README.md)，更新內容在
[CHANGELOG](CHANGELOG.md)（英文）。

## 作者

[Snowy](https://github.com/snowyukitty) 用心做的，蛾和貓也都是。用到的字體等等列在 [CREDITS](CREDITS.md)（英文）。
