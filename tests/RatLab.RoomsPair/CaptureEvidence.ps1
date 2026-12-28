# Called only for the chef scenarios. Keep normal mouse-victory assertions in Check-RemixEvidence.
function Assert-CapturePath([string]$Id, [bool]$Chef, [int]$Minimum, [int]$Maximum, [int]$Gates=0) {
    $owns=($role -cne $rat) -eq $Chef
    $line=Read-TrialRecord " r=1 PATH id=$Id "
    if ($line -cnotmatch " owner=$owns seen=(?<seen>\d+) mm=(?<mm>\d+) max=(?<max>\d+) gates=$Gates near=(?<near>\d+) lag=(?<lag>\d+) ticks=(?<ticks>\d+) step=(?<step>\d+)$" -or
        [int]$Matches.seen -lt 3 -or [int]$Matches.mm -lt $Minimum -or [int]$Matches.mm -gt $Maximum -or
        [int]$Matches.max -notin 1..1600 -or
        ($owns -and ([int]$Matches.ticks -lt 5 -or [int]$Matches.step -notin 1..180)) -or
        (!$owns -and ([int]$Matches.ticks -or [int]$Matches.step)) -or
        ($Gates -and (2*[int]$Matches.near -lt [int]$Matches.seen -or [int]$Matches.lag -gt 2500))) {
        throw "Invalid movement on $role during $Id."
    }
}

function Assert-CaptureRound {
    Assert-MiddleWalk
    $chefObject,$mouseObject,$cageObject=$objectIds[0..2]
    $shelf=$layout -eq 3
    $open=$mode -ceq 'capture-open'
    $drop=$mode -ceq 'capture-drop'
    $cook=$role -cne $rat
    $site=if ($shelf){'shelf'}else{'alarm'}
    $order=@(' r=1 TRIAL ',' r=1 LIVE ',' r=1 identity=',' r=1 PANTRY ')
    if (!$shelf) { $order+=' r=1 TRACK ' }
    if ($open) {
        Assert-CapturePath lock $false 8000 12000
        $order+=' r=1 PATH id=lock '
        if (!$cook) { $order+=" r=1 INPUT use=open owner=$ratId target=$cageObject ticks=[1-9]\d*$" }
        $order+=@(' r=1 DOOR open=True empty=True$',' r=1 DOOR open=False empty=True$')
    }
    if ($shelf) {
        Assert-CapturePath mouse $false 9800 18500
        Assert-CapturePath chef $true 4750 7500
        Assert-CapturePath delivery $true 8800 11500 1
    } else {
        Assert-CapturePath mouse $false 2600 4650
        Assert-CapturePath chef $true 5150 7600
        if ($layout -eq 4) {Assert-CapturePath delivery $true 31000 39500 3}
        else {Assert-CapturePath delivery $true 41000 52500 4}
    }
    $order+=@(' r=1 PATH id=mouse ',' r=1 PATH id=chef '," r=1 INTERCEPT site=$site ")
    $line=Read-TrialRecord " r=1 INTERCEPT site=$site "
    if ($line -cnotmatch ' mouseMm=(?<mouse>\d+) gap=(?<gap>\d+)$' -or [int]$Matches.gap -notin 700..1220 -or
        ($shelf -and [int]$Matches.mouse -notin 1000..1400) -or (!$shelf -and [int]$Matches.mouse -notin 100..470)) {
        throw "Expected intercept near $site."
    }
    if ($cook) { $order+=" r=1 INPUT use=grab owner=$chefId target=$mouseObject ticks=[1-9]\d*$" }
    $order+=" r=1 GRIP id=grab chef=$chefObject mouse=$mouseObject drop=True$"
    if ($drop) {
        Assert-CapturePath release $true 1750 3200
        Assert-CapturePath escape $false 1000 5400
        Assert-CapturePath pursuit $true 1750 3200
        $order+=' r=1 PATH id=release '
        if ($cook) { $order+=" r=1 INPUT use=release owner=$chefId target=$mouseObject ticks=[1-9]\d*$" }
        $order+=@(' r=1 DROP free=True caught=0 trapped=0$',' r=1 PATH id=escape ',' r=1 PATH id=pursuit ')
        if ($cook) { $order+=" r=1 INPUT use=again owner=$chefId target=$mouseObject ticks=[1-9]\d*$" }
        $order+=" r=1 GRIP id=again chef=$chefObject mouse=$mouseObject drop=True$"
    }
    $order+=' r=1 PATH id=delivery '
    if ($cook) { $order+=" r=1 INPUT use=cage owner=$chefId target=$cageObject ticks=[1-9]\d*$" }
    $order+=@(" r=1 CAGED id=$cageObject caught=1 trapped=1 held=False open=False goals=0 stars=2$",
        ' r=1 END result=RatsCaught caught=1 trapped=1 points=0 stars=2$',' r=1 RELEASE ',' r=1 RETURN ')
    Assert-TrialOrder $order
    $uses=if ($cook){if ($drop){4}else{2}}elseif($open){1}else{0}
    if (@($lines -cmatch ' r=1 INPUT ').Count -ne $uses -or @($lines -cmatch ' r=1 END ').Count -ne 1 -or
        @($lines -cmatch ' r=1 (SCORE|PRESS|BELL|EAT) ').Count -or @($lines -cmatch ' r=1 PATH ').Count -ne (3+[int]$open+3*[int]$drop) -or
        @($lines -cmatch ' r=1 GRIP ').Count -ne (1+[int]$drop) -or @($lines -cmatch ' r=1 DROP ').Count -ne [int]$drop -or
        @($lines -cmatch ' r=1 DOOR ').Count -ne (2*[int]$open)) { throw "Unexpected or duplicate actions on $role." }
}

function Assert-OriginalAfterCapture {
    $world=(Read-TrialRecord ' r=2 identity=') -replace '^.* identity=', ''
    $worlds["$role-2"]=$world
    $ids=if ($mode -ceq 'capture-e'){'0:\d+\|1:\d+'}else{'1:\d+\|0:\d+'}
    if ($world -cnotmatch "^native\|$ids\|[A-Za-z0-9_]+(?:,[A-Za-z0-9_]+){4}\|-?\d+,-?\d+,-?\d+\|-143,130,290\|-535,23,-769$" -or
        @($lines -cmatch ' r=2 (LIVE|FOOD|END|INPUT|GRIP|PATH|OFFER|CAGED) ').Count) {throw 'Original restaurant not restored.'}
    foreach ($wall in 2,3) {$null=Read-TrialRecord " r=2 GATE wall=wall_ventilation_hole \($wall\) rays=18 threshold=0$"}
    $null=Read-TrialRecord ' r=2 OK original mouse, chef and cage spawn positions$'
    $null=Read-TrialRecord ' r=2 OK service bell restored$'
    Assert-TrialOrder @(' r=1 RETURN '," r=2 TRIAL case=$mode module=True mode=0 room=0 layout=0 advanced=False reset=True$",
        ' r=2 WORLD room=0 doors=closed stars=4 cards=5$',' r=2 identity=',' r=2 RESTORED caught=0 trapped=0 held=False door=False stars=4 cards=5$',
        ' r=2 RELEASE sync=False plan=False root=False anchors=False mask=False$',' r=2 OK world and fixtures released$',
        ' r=2 RETURN count=4 enabled=False shortcut=0$',' r=3 OK clean exit$'," r=3 PASS checks=[1-9]\d* token=$Token$")
}
