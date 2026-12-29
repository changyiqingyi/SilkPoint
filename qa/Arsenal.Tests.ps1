$ErrorActionPreference='Stop'
$path=Join-Path $PSScriptRoot '..\src\ArsenalCatalog.cs'
$code=[IO.File]::ReadAllText($path)+@'

public static class ArsenalChecks {
    public static string Check(){
        var entries=new System.Collections.Generic.HashSet<string>();
        var ids=new System.Collections.Generic.HashSet<string>();
        foreach(var t in BonusTool.All){
            if(!entries.Add(t.Name) || !ids.Add(t.Item) || t.Count<1 || t.Speed<0)
                throw new System.Exception("invalid entry "+t.Name);
            if(!BonusTool.Matches(t.Root,t.Root+"(Clone)") || BonusTool.Matches(t.Root,t.Root+" Extra") ||
                BonusTool.Matches(null,t.Root))throw new System.Exception("scope "+t.Name);
        }
        if(!ids.SetEquals(new[]{"Straight Pin","Tri Pin","Curve Claws","Pimpilo","Tack","Curve Claws Upgraded",
            "Dustpilo","Cogwork Saw","Shakra Ring","Conch Drill","Lightning Rod","Sting Shard","Cogwork Flier"}))
            throw new System.Exception("wrong set");
        return "PASS 13 unique tool entries, stock guard scope and prefab names";
    }
}
'@
Add-Type -TypeDefinition $code
[SilkPoint.ArsenalChecks]::Check()
