namespace Scanner.Core;
public static class FontProfile
{
 public static readonly string[] Names=["UltraCompact","Compact","Medium","Large"];
 public static string Validate(string? name)=>Names.Contains(name)?name!:"Medium";
 public static double Factor(string? name)=>Validate(name) switch{"UltraCompact"=>.8,"Compact"=>.9,"Large"=>1.2,_=>1};
 public static double RoleSize(double size)=>size<=12?12:size<=14?14:20;
}
