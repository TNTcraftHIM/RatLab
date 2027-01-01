# 对局消息的预期长度只写在这里，含局次和种类。格式见 docs/protocol.md 的「消息」一节。
# 探针按待测插件里的结构现算（Packet.cs），核对脚本拿它和这张表比。
# Numbers 只算 Tuning 那一段。登记职业每个再加 12 字节和每项 4 字节。
$RatLabWire = [ordered]@{
    State = 310; Tasks = 35; Numbers = 7; Effect = 41; Gamble = 55; Card = 40; Press = 53; Choice = 6
    # 20 号双向复用。Paper 是客机请求，PaperEffect 是房主发来的空正文特效。
    Report = 33; Exile = 23; Ready = 17; Care = 31; Snare = 18; Cage = 22; Paper = 13; PaperEffect = 5; Sight = 30
    Kick = 26; KickCounts = 8; Kitchen = 30; SabotageSound = 13; Slip = 14; Send = 55
}
# 开局数值里 Tuning 的项数，每项一个字节。
$RatLabSettings = 2
$RatLabLayout = 'wire=' + (@($RatLabWire.Keys | ForEach-Object { "${_}:$($RatLabWire[$_])" }) -join ',') + " settings=$RatLabSettings"

# 职业在线上的编号，是「ratlab.advanced.职业名」的 64 位 FNV-1a。探针印成 16 位十六进制。
function Get-RatLabRoleKey([string]$Name) {
    $hash = 14695981039346656037ul
    foreach ($byte in [Text.Encoding]::UTF8.GetBytes("ratlab.advanced.$($Name.ToLowerInvariant())")) {
        $hash = [ulong](([bigint]($hash -bxor $byte) * 1099511628211) % [bigint]::Pow(2, 64))
    }
    $hash.ToString('x16')
}
