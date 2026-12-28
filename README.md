# OreBench

作者のPC(Ryzen 9 7900X, 12コア/24スレッド)が上位に食い込むために作られた、ネタのベンチマークソフトです。
計算も計測も本物ですが、測定アルゴリズムの都合で、24スレッドを超えるとスコアが下がります。

## 使い方

.NET 10 SDK が必要です。

```
dotnet run -c Release --project src/OreBench            # 測定(約1分)
dotnet run -c Release --project src/OreBench -- --long  # 約2分かけて測る(環境誤差が気になる人向け)
dotnet run -c Release --project src/OreBench -- sweep   # スレッド数ごとの実測
dotnet run -c Release --project src/OreBench -- emulate # 多コア環境の競合を再現(開発用)
```

`--long` は `sweep` と `emulate` にも付けられます。

## なぜ24スレッドを超えると下がるのか

各スレッドは行列積を「トランザクション」として実行します。共有データは直近16世代しか保持されないため、
計算中に他のスレッドが世代を進めすぎると、その計算は無効になります(DBの "snapshot too old" と同じ現象)。
スコアは有効だった計算の数です。無効分を含む総計算数も併せて表示します。
