using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
class CaptureFixture {
    public static int Main(string[] args) {
        File.WriteAllText(args[0],new JavaScriptSerializer().Serialize(args.Skip(1).ToArray()),new UTF8Encoding(false));
        return 7;
    }
}
