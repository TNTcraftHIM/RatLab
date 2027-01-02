#Requires -Version 7.0
# Windows-only. Exercise the real HarmonyX with synthetic game objects in isolated CLR processes.
param([switch]$PracticeFlight)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'The Harmony smoke test requires Windows and .NET Framework 4.8.' }
$root = Split-Path $PSScriptRoot
$base = Join-Path $root '.artifacts/smoke'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$dotnet = Split-Path (Get-Command dotnet).Source
$compiler = Get-ChildItem "$dotnet\sdk\10.*\Roslyn\bincore\csc.dll" | Select-Object -Last 1 -ExpandProperty FullName
if (!$compiler) { throw 'Install the .NET 10 SDK.' }
New-Item -Type Directory -Path $base -Force | Out-Null
& dotnet msbuild "$root/src/RatLab.API/RatLab.API.csproj" -nologo -t:GenerateRatLabVersion "-p:IntermediateOutputPath=$base/"
if ($LASTEXITCODE) { throw 'Generating the smoke plugin version failed.' }
foreach ($library in '0Harmony','MonoMod.Utils','MonoMod.RuntimeDetour','Mono.Cecil') {
    Copy-Item -LiteralPath "$root/.deps/BepInEx/core/$library.dll" -Destination $base -Force
}
# Both the standard and PracticeFlight runs replay the archived task cases.
$flags = @('/noconfig','/nologo','/langversion:10','/nostdlib','/codepage:65001','/warnaserror+','/define:RATLAB_TRIALS',
    "/r:$framework\mscorlib.dll", "/r:$framework\System.dll", "/r:$framework\System.Core.dll", '/r:0Harmony.dll')
if ($PracticeFlight) { $flags += '/define:RATLAB_PRACTICE' }
function Compile-Fixture {
    & dotnet $compiler @flags @args
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $args" }
}

Push-Location $base
try {
    $fixture = "$root/tests/RatLab.Smoke"
    # The transport precedes API. Give it the same generated release constant without taking an API dependency.
    Compile-Fixture /out:Engine.dll /target:library RatLabVersion.g.cs "$root/tests/TestTransport.cs" "$fixture/Engine.cs" "$fixture/World.cs" `
        "$fixture/Audio.cs" "$fixture/GoalWorld.cs" "$fixture/ShepherdWorld.cs" "$fixture/TaskScene.cs" "$fixture/TrapWorld.cs" "$fixture/DuelWorld.cs"
    $flags += '/r:Engine.dll'
    foreach ($mod in 'API','Config','QoL','Advanced') {
        # Test gameplay, motion and authority in the CLR. Rendering, FMOD and scene physics need Unity.
        $sceneFiles = 'TextTable.Font.cs','Board.cs','Board.Kit.cs','Board.Rows.cs','Board.Focus.cs','LobbyNote.cs','IntroReminder.cs','ResultsFit.cs','ViewDiagnostics.cs',
            'NativeHud.cs','NativeHud.Roles.cs','HudMarkers.cs','HudArt.cs','RoleIcons.cs','HudFeedback.cs',
            'MoleMarks.cs','MoleEyes.cs','MoleBoard.cs','MoleMap.cs','MoleHighlights.cs','TaskOutline.cs','TaskOutlinePass.cs','TaskMaterials.cs',
            'ShepherdHud.cs','RoleIntro.cs','ChefChoiceHud.cs','ScoutVision.cs',
            'CloakVisual.cs','WispVisual.cs','FadedLit.cs','PuppetLook.cs','PropLook.cs','DuelHud.cs','DuelMark.cs','DuelWarningFlash.cs','DuelStageRoom.cs','AwayModel.cs',
            'ExileHud.cs','AimFx.cs','GambleFloor.cs','PaperSheet.cs','FlourDust.cs','BanishCourse.cs','RopeVisual.cs','OrdersView.cs','OrdersInput.cs',
            'StandIn.cs','Restaurant.cs','RestaurantMap.cs','FieldEffects.cs','TrailView.cs','ScoutAlert.cs','ScoutSight.cs','TrapPreview.cs',
            'GasMist.cs','TrapModel.cs','CoffeeStations.cs','TVStations.cs','SafeStations.cs','WineStations.cs','PhoneClue.cs',
            'WireShuffle.cs','BowlStage.cs','BowlHud.cs','BowlProps.Scene.cs','TarotHud.cs',
            'TimingCheck.cs','TimingCheckView.cs','CareHint.cs','BreakFree.cs','TrapCoat.cs'
        $paths = @(Get-ChildItem "$root/src/RatLab.$mod" -Recurse -Filter '*.cs' |
            Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' -and $_.Name -notin $sceneFiles } |
            Select-Object -ExpandProperty FullName)
        if ($mod -eq 'API') {
            # .NET Framework 4.8 has no MemoryMarshal, so role data uses a stand-in built on Marshal.
            $paths = @($paths | Where-Object { $_ -notlike '*\RoleData.cs' }) + 'RatLabVersion.g.cs' + "$fixture/RoleData.cs"
        }
        if ($mod -eq 'Config') { $paths += "$fixture/Board.cs" }
        if ($mod -eq 'Advanced') { $paths += "$fixture/NativeHud.cs","$fixture/SceneEffects.cs","$fixture/Framework.cs" }
        if ($PracticeFlight -and $mod -eq 'Advanced') {
            # Both runs use the multiplayer Session. Keep the separate solo lessons out of the flight fixture.
            foreach ($name in 'CageCheck','CageSlip','CageSlipView','CaughtTrap','LocalView','Tarot','Roles/RoleRuntime','RoundSummary','KickAction','KickPrompt','TaskKick','KitchenInteract') {
                $source = [IO.Path]::GetFullPath("$root/src/RatLab.Advanced/$name.cs")
                $paths = @($paths | Where-Object { $_ -ne $source })
                $generated = [IO.Path]::GetFileName($name) + '.g.cs'
                Set-Content -LiteralPath $generated -Encoding utf8 -Value @('#undef RATLAB_PRACTICE', (Get-Content -Raw -LiteralPath $source))
                $paths += $generated
            }
        }
        # Match the per-assembly manifest names from Directory.Build.props.
        $resources = @(Get-ChildItem -LiteralPath "$root/src/RatLab.$mod/Text" -File -Filter '*.tsv' |
            ForEach-Object { "/resource:$($_.FullName),RatLab.$($_.Name)" })
        Compile-Fixture /target:library "/out:RatLab.$mod.dll" @resources @paths
        if ($mod -eq 'API') { $flags += '/r:RatLab.API.dll' }
    }
    # Decode captured packets using the real field layout, without loading Advanced in API-only runs.
    $advanced = "$root/src/RatLab.Advanced"
    $schema = @("$advanced/Rules/Frame.cs", "$advanced/Network/Frame.cs", "$advanced/Network/Message.cs", "$advanced/Network/RoleKeys.cs",
        "$advanced/Network/ScoutSignal.cs", "$advanced/Roles/IRoleWire.cs", "$advanced/Rules/Tuning.cs",
        "$advanced/Rules/Roster.cs", "$advanced/Rules/JobDraw.cs", "$advanced/Rules/RotationDeck.cs", "$advanced/Rules/OvenGoal.cs",
        "$advanced/Rules/MoleView.cs", "$advanced/Rules/TaskProgress.cs", "$advanced/Rules/TaskAmounts.cs",
        "$advanced/Trials/Rules/TaskProgress.Trials.cs", "$advanced/Trials/Rules/MeteredPour.cs",
        "$advanced/Rules/WispRules.cs", "$advanced/Rules/DuelState.cs", "$advanced/Rules/ExileState.cs",
        "$advanced/Rules/DodgeWave.cs", "$advanced/Rules/OrdersRound.cs", "$advanced/Rules/CageMoveRules.cs", "$advanced/Rules/CardMessages.cs",
        "$advanced/Rules/TarotRules.cs","$advanced/Rules/TarotOdds.cs","$advanced/Rules/TimingWindow.cs","$advanced/Rules/PaperTaskRules.cs")
    Compile-Fixture /out:RatLab.Smoke.exe /target:exe "/resource:$root/extensions/RatLab.Rooms/Text/rooms.tsv,RatLab.rooms.tsv" `
        "/resource:$fixture/external-smoke.tsv,RatLab.external-smoke.tsv" `
        "$fixture/Scenarios.cs" "$fixture/Wire.cs" "$fixture/BoardScenarios.cs" "$fixture/RoleScenarios.cs" "$fixture/PanelSettingsScenarios.cs" "$fixture/WildcardScenarios.cs" "$fixture/SkillsV12.cs" `
        "$fixture/GameplayScenarios.cs" "$fixture/PuppetScenarios.cs" "$fixture/PuppetViewScenarios.cs" "$fixture/PropScenarios.cs" `
        "$fixture/DoorScenarios.cs" "$fixture/CageHungerScenarios.cs" "$fixture/CageSlipScenarios.cs" "$fixture/SpiritVesselScenarios.cs" "$fixture/ScoutSignalScenarios.cs" `
        "$fixture/GoalLockScenarios.cs" "$fixture/ShepherdScenarios.cs" "$fixture/ShepherdJumpScenarios.cs" `
        "$fixture/ReportPaceScenarios.cs" "$fixture/TaskScenarios.cs" "$fixture/CandleScenarios.cs" "$fixture/TaskModeScenarios.cs" `
        "$fixture/TaskKickScenarios.cs" "$fixture/KitchenScenarios.cs" "$fixture/ExternalTaskScenarios.cs" `
        "$fixture/PhoneScenarios.cs" "$fixture/PourScenarios.cs" "$fixture/SinkScenarios.cs" "$fixture/PaperScenarios.cs" "$fixture/PoisonScenarios.cs" "$fixture/WispScenarios.cs" `
        "$fixture/TrapScenarios.cs" "$fixture/InjuryScenarios.cs" "$fixture/TugScenarios.cs" `
        "$fixture/HunterScenarios.cs" "$fixture/SentryScenarios.cs" "$fixture/ChefChoiceScenarios.cs" "$fixture/DuelScenarios.cs" `
        "$fixture/ExileScenarios.cs" "$fixture/CardScenarios.cs" "$fixture/RoundSummaryChecks.cs" `
        "$fixture/LanguageScenarios.cs" "$fixture/LifecycleScenarios.cs" "$fixture/ListenScenarios.cs" "$fixture/LobbyScenarios.cs" @schema
    foreach ($mask in 0..7) {
        & .\RatLab.Smoke.exe $mask
        if ($LASTEXITCODE -ne 0) { throw "Simulated module combination $mask failed." }
    }
} finally {
    Pop-Location
}
