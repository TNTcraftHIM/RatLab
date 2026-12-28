function New-TestPath([string]$id,[bool]$owner,[int]$mm,[int]$gates=0) {
    $t=if($owner){120}else{0}
    $s=if($owner){72}else{0}
    $n=if($gates){55}else{0}
    $lag=if($gates){350}else{0}
    "$prefix PATH id=$id owner=$owner seen=57 mm=$mm max=165 gates=$gates near=$n lag=$lag ticks=$t step=$s"
}
function New-CaptureRecords {
    if ($mode -ceq 'capture-open') {
        New-TestPath lock $mouse 9400
        if($mouse) {"$prefix INPUT use=open owner=$ratId target=19 ticks=4"}
        "$prefix DOOR open=True empty=True"
        "$prefix DOOR open=False empty=True"
    }
    New-TestPath mouse $mouse $(if($layout -eq 3){13000}else{3220})
    New-TestPath chef (!$mouse) 6100
    if($layout -eq 3){"$prefix INTERCEPT site=shelf mouseMm=1215 gap=970"}
    else{"$prefix INTERCEPT site=alarm mouseMm=310 gap=970"}
    if (!$mouse) {"$prefix INPUT use=grab owner=$chefId target=12 ticks=12"}
    "$prefix GRIP id=grab chef=11 mouse=12 drop=True"
    if ($mode -ceq 'capture-drop') {
        New-TestPath release (!$mouse) 2290
        if (!$mouse) {"$prefix INPUT use=release owner=$chefId target=12 ticks=6"}
        "$prefix DROP free=True caught=0 trapped=0"
        New-TestPath escape $mouse 3330
        New-TestPath pursuit (!$mouse) 2310
        if (!$mouse) {"$prefix INPUT use=again owner=$chefId target=12 ticks=10"}
        "$prefix GRIP id=again chef=11 mouse=12 drop=True"
    }
    New-TestPath delivery (!$mouse) @(9660,37420,47620)[$layout-3] @(1,3,4)[$layout-3]
    if (!$mouse) {"$prefix INPUT use=cage owner=$chefId target=19 ticks=9"}
    "$prefix CAGED id=19 caught=1 trapped=1 held=False open=False goals=0 stars=2"
    "$prefix END result=RatsCaught caught=1 trapped=1 points=0 stars=2"
    "$prefix RELEASE sync=False plan=False root=False anchors=False mask=False"
    "$prefix OK world and fixtures released"
    "$prefix RETURN count=4 enabled=False shortcut=0"
    $next="$line r=2"
    "$next TRIAL case=$mode module=True mode=0 room=0 layout=0 advanced=False reset=True"
    "$next GATE wall=wall_ventilation_hole (2) rays=18 threshold=0"
    "$next GATE wall=wall_ventilation_hole (3) rays=18 threshold=0"
    "$next OK original mouse, chef and cage spawn positions"
    "$next OK service bell restored"
    "$next WORLD room=0 doors=closed stars=4 cards=5"
    "$next identity=native|${ratId}:13|${chefId}:14|StealRing,GasLeak,ChewCables,PlayTape,RingBell|20,30,50|-143,130,290|-535,23,-769"
    "$next RESTORED caught=0 trapped=0 held=False door=False stars=4 cards=5"
    "$next RELEASE sync=False plan=False root=False anchors=False mask=False"
    "$next OK world and fixtures released"
    "$next RETURN count=4 enabled=False shortcut=0"
    "$line r=3 OK clean exit"
    "$line r=3 PASS checks=88 token=$token"
}
$captureFaults=@(
    @{a='GRIP id=grab chef=11 mouse=12';b='GRIP id=grab chef=11 mouse=19'}
    @{a='ticks=120 step=72';b='ticks=120 step=310'}
    @{a='gates=1 near=55';b='gates=0 near=55'}
    @{a='gates=3 near=55';b='gates=1 near=55'}
    @{a='gates=4 near=55';b='gates=0 near=55'}
    @{a='near=55 lag=350';b='near=9 lag=350'}
    @{a='near=55 lag=350';b='near=55 lag=2780'}
    @{a='CAGED id=19';b='CAGED id=12'}
    @{a='caught=1 trapped=1';b='caught=1 trapped=0'}
    @{a='INPUT use=grab';b='INPUT use=wrong'}
    @{a='INPUT use=open';b='INPUT use=missing'}
    @{a='INPUT use=release';b='INPUT use=missing'}
    @{a='INPUT use=again';b='INPUT use=grab'}
    @{a='DROP free=True';b='DROP free=False'}
    @{a='DOOR open=False';b='DOOR open=True'}
    @{a='result=RatsCaught';b='result=RatsCompletedGoals'}
    @{a='RESTORED caught=0';b='RESTORED caught=1'}
    @{a='doors=closed';b='doors=open'}
    @{a='gap=970';b='gap=2280'}
    @{a='held=False open=False';b='held=True open=False'}
    @{a='|20,30,50|-143';b='|20,30,80|-143';single=$true}
)
