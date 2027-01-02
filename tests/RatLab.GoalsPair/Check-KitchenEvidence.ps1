# Check-PairEvidence has already checked the fixture, build, startup, peer and protocol.
function Test-KitchenRecords {
    function Read-KitchenRecord([string]$Pattern) {
        $line = if ($trace.Count) { $trace.Dequeue() } else { '<end>' }
        if ($line -cmatch "^$Pattern$") { return $Matches }
        throw "$role r=$round expected $Pattern, got $line"
    }

    # The native prompt, the Unity Use edge and the key release must describe one action.
    function Read-KitchenKey([string]$Action, [int]$LastFrame, [int]$Done) {
        $bag, $prompt = if ($Action -in 'cut1','cut2') { '[0-3]',"割开面粉袋（$Done/2）" } else { '-1',"烧掉厕纸团（$Done/4）" }
        $point = '\(-?\d+\.\d{3}, -?\d+\.\d{3}, -?\d+\.\d{3}\)'
        $contact = Read-KitchenRecord "kitchen contact=$Action bag=(?<bag>$bag) at=$point eye=$point use=$prompt held=(?<held>\d+)"
        $press = Read-KitchenRecord "kitchen key=$Action pressed=True use=True frame=(?<frame>[1-9]\d*)"
        if ([int]$press.frame -le $LastFrame) { throw "Stale Kitchen key frame at $Action." }
        $release = Read-KitchenRecord "KITCHEN_KEY action=$Action item=(?<held>\d+) key=E"
        return @{ frame=[int]$press.frame; bag=$contact.bag; contact=$contact.held; held=$release.held }
    }

    function Read-BurnPage([int]$Amount) {
        $page = Read-KitchenRecord "KITCHEN_PAGE amount=$Amount card=(?<card>.+) short=(?<todo>.+)"
        $title = "• 用火烧掉厕纸团 $Amount/4"
        if ($page.todo -cmatch '厕纸团位置|---MISSING---|\?\?\?' -or
            ($Amount -lt 4 -and ($page.card -cne "$title~<i>厕纸团位置：卫生间</i>~<i>位置：餐厅" -or
                !$page.todo.Contains("~$title <size=70%>(餐厅)</size>~"))) -or
            ($Amount -eq 4 -and ($page.card -cne "<s>$title</s>" -or $page.todo.Contains('厕纸团')))) {
            throw "Wrong burn text at $Amount."
        }
        Compare-ExpandedRecord "burn-page-$Amount" $page[0]
    }

    $server = $role -ceq 'host'
    $previous = 0
    $records = '(POOL |KITCHEN_|kitchen (start |devices |contact=|key=)|identity=|RETURN |OK kitchen props )'
    $rounds = ($events -creplace "^$role r=(\d+) .*",'$1') -join ''
    if ($rounds -cnotmatch '^0+1+2+3+$' -or @($events -cmatch " r=[03] $records| r=[0-2] PASS ").Count) {
        throw "Invalid Kitchen round order on $role."
    }
    foreach ($round in 1,2) {
        $rows = @($events -cmatch "^$role r=$round " -creplace "^$role r=$round ",'')
        $trace = [Collections.Generic.Queue[string]]::new([string[]]@($rows -cmatch "^$records"))
        $chef = $server -eq ($round -eq 1)
        $owner = 2 - $round
        foreach ($label in 'same lobby task options options-0',
            'clean lobby and both Advanced reports','real actors and native restaurant','same world and chosen goals',
            'kitchen opening cards and theme','kitchen registry and unlocked task frame','kitchen score, hands and flour reset',
            'mouse starts with its original skin','four distinct real paper balls',
            'duplicate cut awards nothing and does not refresh the white coat','two completed kitchen goals and no extra credit',
            'kitchen requests and replicated progress belong to this round','cleared tasks and local session') {
            $null = Get-ExpandedRecord "^OK $label$"
        }
        if ($server) {
            $null = Get-ExpandedRecord '^OK kitchen goals use their enabled defaults$'
            $null = Get-ExpandedRecord '^OK real draw opens both kitchen tasks$'
        }
        $null = Read-KitchenRecord 'POOL step=1 enabled=1536 lock=0 retired=0'
        $draws = if ($server) { '1/1/True' } else { '0/0/False' }
        $start = Read-KitchenRecord "kitchen start keyboard=(?<keyboard>True|False) mouse=(?<mouse>True|False) theme=$round cuts=2 burns=4 open=1010,1011 draws=$draws features=0 lock=0 points=0"
        $world = Read-KitchenRecord "KITCHEN_WORLD (?<body>epoch=(?<epoch>[1-9]\d*) theme=$round rat=$owner chef=$($round-1) cuts=2 burns=4 deck=1010,1011,7,3 stars=3)"
        $epoch = [uint32]$world.epoch
        if ($epoch -eq $previous) { throw "Stale Kitchen epoch on $role." }
        $previous = $epoch
        Compare-ExpandedRecord world $world.body
        $null = Read-KitchenRecord "identity=$($world.body) chefHere=$chef"
        if (!$chef) {
            # Batch mode can lack devices. Only the acting peer adds the ones it needs.
            $keyboard = $start.keyboard -ceq 'False'
            $mouse = $start.mouse -ceq 'False'
            $null = Read-KitchenRecord "kitchen devices addedKeyboard=$keyboard addedMouse=$mouse use=True"
            $key = @{ frame=0 }
        }

        # Replaying the first request sends no new key press and must not open another sack.
        $mask = $cuts = 0
        foreach ($stage in 'first','repeat','second') {
            $points = [int]($stage -eq 'second')
            if ($stage -ne 'repeat') { $cuts++ }
            if (!$chef -and $stage -ne 'repeat') {
                $key = Read-KitchenKey "cut$cuts" $key.frame ($cuts - 1)
            }
            $cut = Read-KitchenRecord "KITCHEN_CUT stage=$stage bag=(?<bag>[0-3]) knife=(?<knife>\d+) mask=(?<mask>\d+) white=True stars=$(3-$points) points=$points"
            $bit = 1 -shl [int]$cut.bag
            if ($stage -eq 'first') { $knife = $cut.knife }
            $seen = ($mask -band $bit) -ne 0
            $mask = $mask -bor $bit
            if ($seen -ne ($stage -eq 'repeat') -or [int]$cut.mask -ne $mask) {
                throw "Wrong flour bag or mask at $stage."
            }
            if (!$chef -and $stage -ne 'repeat' -and $key.bag -cne $cut.bag) { throw "Wrong target bag at $stage." }
            if ($cut.knife -cne $knife -or (!$chef -and ($key.held -cne $knife -or $key.contact -cne $knife))) {
                throw "Wrong knife at $stage."
            }
            Compare-ExpandedRecord "cut-$stage" $cut[0]
        }

        # Three papers may use the same candle. The fourth burn requires a lighter.
        $items = [Collections.Generic.HashSet[uint64]]::new()
        $null = $items.Add([uint64]$knife)
        $pickups = @($knife)
        $candles = [Collections.Generic.HashSet[uint64]]::new()
        $amount = 0
        Read-BurnPage 0
        foreach ($stage in 'candle','candle2','candle3','lighter') {
            $amount++
            $points = if ($amount -eq 4) { 2 } else { 1 }
            if (!$chef) { $key = Read-KitchenKey $stage $key.frame ($amount - 1) }
            $burn = Read-KitchenRecord "KITCHEN_BURN stage=$stage paper=(?<paper>\d+) target=(?<target>\d+) consumed=True kept=True amount=$amount stars=$(3-$points) points=$points"
            $source = [uint64]$burn.target
            if (!$items.Add([uint64]$burn.paper) -or
                (($stage -eq 'lighter' -or $candles.Add($source)) -and !$items.Add($source))) {
                throw "Reused Kitchen object at $stage."
            }
            $held = if ($stage -eq 'lighter') { $burn.target } else { $burn.paper }
            if (!$chef -and ($key.held -cne $held -or $key.contact -cne $held)) { throw "Wrong held item at $stage." }
            $pickups += $burn.paper
            Compare-ExpandedRecord "burn-$stage" $burn[0]
            Read-BurnPage $amount
        }
        if ($chef) {
            if (@($rows -cmatch '^INPUT ').Count) { throw 'Unexpected chef input in Kitchen.' }
        } else {
            $null = Get-ExpandedRecord '^OK used sack no longer offered$'
            if (@($rows -cmatch '^OK mouse is physically beside the selected candle$').Count -ne 3) {
                throw 'Missing physical candle approaches.'
            }
            $null = Get-ExpandedRecord '^OK mouse still holds the fourth paper over the table$'
            $null = Get-ExpandedRecord '^OK lighter aimed at a loose dining-table paper$'
            Test-GoalInput PickUpInteractable ($pickups + $held)
        }
        $rat = if ($round -eq 1) { 'one' } else { 'host' }
        $awards = @($rows -cmatch '^AWARD ')
        if ($awards.Count -ne 2 -or $awards[0] -cne "AWARD id=1010 left=2 actor=$rat titleAndCredit=True" -or
            $awards[1] -cne "AWARD id=1011 left=1 actor=$rat titleAndCredit=True") {
            throw "Wrong Kitchen awards on $role r=$round."
        }

        # Only the remote rat sends six interactions and one replay to the server.
        $requests = if ($server -and $round -eq 1) { 7 } else { 0 }
        $frames = if ($server) { '0' } else { '[1-9]\d*' }
        $null = Read-KitchenRecord "KITCHEN_WIRE requests=$requests frames=$frames invalid=0"
        $null = Read-KitchenRecord "KITCHEN_END epoch=$epoch clean=True mask=$mask amount=4 points=2 stars=1"
        $null = Read-KitchenRecord "RETURN epoch=$epoch progress=0"
        $null = Read-KitchenRecord 'OK kitchen props and progress cleared'
        if ($trace.Count) { throw "Extra Kitchen observation on $role r=$round." }
    }
    $round = 3
    $rows = @($events -cmatch "^$role r=3 " -creplace "^$role r=3 ",'')
    $null = Get-ExpandedRecord '^OK clean exit$'
    $null = Get-ExpandedRecord "^PASS checks=[1-9]\d* token=$Token$"
}
