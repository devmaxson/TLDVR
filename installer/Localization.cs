using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

partial class Setup {
    static readonly Lazy<Dictionary<string,string>> Translation = new Lazy<Dictionary<string,string>>(LoadTranslation);
    static Dictionary<string,string> LoadTranslation(){
        CultureInfo ui=CultureInfo.CurrentUICulture;
        string code=ui.TwoLetterISOLanguageName;
        if(code=="zh")code=ui.Name.StartsWith("zh-Hant",StringComparison.OrdinalIgnoreCase)||ui.Name.EndsWith("-TW")||ui.Name.EndsWith("-HK")||ui.Name.EndsWith("-MO")?"zh-Hant":"zh-Hans";
        if(code=="pt")code=ui.Name.EndsWith("-BR",StringComparison.OrdinalIgnoreCase)?"pt-BR":"pt-PT";
        if(code=="nb"||code=="nn")code="no";
        using(var stream=typeof(Setup).Assembly.GetManifestResourceStream("TLDVR.Locales")){
            if(stream==null)return new Dictionary<string,string>();
            using(var reader=new StreamReader(stream)){
                var all=new JavaScriptSerializer().Deserialize<Dictionary<string,Dictionary<string,string>>>(reader.ReadToEnd());
                Dictionary<string,string> translations;
                return all.TryGetValue(code,out translations)?translations:new Dictionary<string,string>();
            }
        }
    }
    static string Localized(string english){string translated;return Translation.Value.TryGetValue(english,out translated)?translated:english;}
}
