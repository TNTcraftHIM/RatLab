#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference='Stop'
$check="$PSScriptRoot/Check-TrioEvidence.ps1"
& $check -Destination $Destination -Token $Token *> $null
$seats=@{}
foreach($role in 'host','one','two') {
    $hit=Select-String -LiteralPath "$Destination/$Token-$role.log" -Pattern ' match epoch=\d+ local=\d+ job=(Chef|Strongman|None) actor='
    $seats.Add($hit.Matches[0].Groups[1].Value,$role)
}
$temp=Join-Path ([IO.Path]::GetTempPath()) ('ratlab-meal-'+[guid]::NewGuid().ToString('N'))
$files='trio.json',"$Token-permit","$Token-host.log","$Token-one.log","$Token-two.log"
$count=0
function Test-MealRejection([string]$Role,[string]$Pattern,[string]$Replacement,[string]$Expected) {
    $path=Join-Path $temp "$Token-$Role.log"
    $original=[IO.File]::ReadAllText($path)
    $changed=[regex]::new($Pattern).Replace($original,$Replacement,1)
    if ($changed -ceq $original) {throw "Missing sample $Pattern"}
    [IO.File]::WriteAllText($path,$changed)
    try { & $check -Destination $temp -Token $Token *> $null }
    catch {
        if (!$_.Exception.Message.Contains($Expected)) { throw }
        $script:count++
        return
    }
    finally { [IO.File]::WriteAllText($path,$original) }
    throw "Incorrectly accepted $Pattern"
}
New-Item -Path $temp -ItemType Directory | Out-Null
try {
    foreach($file in $files) { Copy-Item -LiteralPath "$Destination/$file" -Destination $temp }
    Test-MealRejection host 'channel=ratlab\.advanced\.v23' 'channel=ratlab.advanced.v22' 'channel='
    Test-MealRejection host 'mealWire index=1 bytes=21' 'mealWire index=1 bytes=17' 'mealWire index=1'
    Test-MealRejection host ' target=\d+ corpse=0' ' target=999999 corpse=0' 'mealWire index='
    Test-MealRejection host 'hold attempt=2 elapsed=\S+' 'hold attempt=2 elapsed=0.200' 'bad timer span'
    Test-MealRejection $seats.Strongman 'candidate=True ray=True' 'candidate=True ray=False' 'targetHit attempt='
    Test-MealRejection $seats.Strongman 'nativeCandidate=True' 'nativeCandidate=False' 'offer attempt='
    Test-MealRejection $seats.Strongman 'keyDown attempt=1 viaPlayer=True' 'keyDown attempt=1 viaPlayer=False' 'keyDown attempt=1'
    Test-MealRejection $seats.Strongman 'keyUp count=1 viaPlayer=True' 'keyUp count=1 viaPlayer=False' 'keyUp count=1'
    Test-MealRejection $seats.Strongman 'inputFrame=\d+' 'inputFrame=0' 'progress attempt='
    Test-MealRejection $seats.Strongman 'feed power=35' 'feed power=70' 'feed power=35'
    Test-MealRejection $seats.Strongman 'actual=0[.,]000000 metres=' 'actual=0.040000 metres=' 'stamina mismatch'
    Test-MealRejection $seats.None ' font=\S+ left=' ' font=12 left=' 'warning not visible'
    Test-MealRejection $seats.None ' visible=True overflow=False text=你要被吃了' ' visible=False overflow=False text=你要被吃了' 'warning not visible'
    Test-MealRejection $seats.None 'altarPrompt shown=True' 'altarPrompt shown=False' 'altarPrompt shown=True'
    Test-MealRejection $seats.None 'altarKey count=1 viaPlayer=True' 'altarKey count=1 viaPlayer=False' 'altarKey count=1'
    Test-MealRejection $seats.None ' fresh=\d+ client=' ' fresh=999999 client=' 'wrong revived body'
    Test-MealRejection host ' uses=\d+->\d+ job=' ' uses=3->1 job=' 'wrong revived body'
    Test-MealRejection host ' span=\S+ held=' ' span=0.3 held=' 'bad stun window'
    Test-MealRejection host 'rushResult travel=\S+' 'rushResult travel=0.5' 'bad shove'
    Test-MealRejection $seats.None 'profile stage=exit saveHook=True' 'profile stage=exit saveHook=False' 'profile stage=exit'
    Test-MealRejection host ' OK no NGO bindings after disconnect' ' bindings remain' 'no NGO bindings'
    Test-MealRejection $seats.Strongman ' OK lobby retires match' ' stale lobby' 'lobby retires match'
    Write-Host "Rejected $count changed observations for $Token. Source logs untouched."
}
finally {
    foreach ($file in $files) {
        $path=Join-Path $temp $file
        if(Test-Path -LiteralPath $path) {Remove-Item -LiteralPath $path}
    }
    Remove-Item -LiteralPath $temp
}
