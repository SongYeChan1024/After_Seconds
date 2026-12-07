param([Parameter(Mandatory=$true)][string]$Project)
$project=(Resolve-Path -LiteralPath $Project).Path
$sp=Join-Path $project 'Assets/Afrer_Seconds/02.Scripts/Editor/Colony/ColonyBuilder.cs'
$src=[io.file]::ReadAllText($sp)
if($src.Contains('public static void ApplyHabitatDetails(')){Write-Output 'Scoped hook already present.';exit 0}
$root=Join-Path $project 'Assets/Afrer_Seconds'
foreach($key in 'HabitatDetailA','HabitatDetailB','HabitatDetailC','HabitatCargoDetail'){
    $source=Get-ChildItem -LiteralPath $root -File -Recurse -Filter ($key+'.cs') | Where-Object { $_.FullName -match '[/\\]Editor[/\\]' }
    if(!$source){throw ('Missing editor integration: '+$key)}
}
$method=@'
    public static void ApplyHabitatDetails(Transform region, ColonyPlan plan)
    {
        if (!region || region.name != RegionNames[0])
            throw new ArgumentException("Subject Habitat region expected.", nameof(region));
        var rooms = region.Find("Rooms");
        if (!rooms) throw new InvalidOperationException("Subject Habitat room hierarchy is missing.");
        HabitatDetailA.Apply(rooms);
        HabitatDetailB.Apply(rooms);
        HabitatDetailC.Apply(rooms);
        HabitatCargoDetail.Apply(region, 0, plan);
    }


'@
$point='    public static ColonyPlan ReadPlan()'
$slot='                ColonyReflections.Apply(pending);'
if(([regex]::Matches($src,[regex]::Escape($point))).Count -ne 1 -or ([regex]::Matches($src,[regex]::Escape($slot))).Count -ne 1){throw 'Builder changed; re-review before installation.'}
$nl=if($src.Contains("`r`n")){"`r`n"}else{"`n"}
$method=$method.Replace("`r`n","`n").Replace("`n",$nl)
$src=$src.Replace($point,$method+$nl+$point).Replace($slot,'                if (s == 0) ApplyHabitatDetails(region.transform, plan);'+$nl+$slot)
[IO.File]::WriteAllText($sp,$src)
