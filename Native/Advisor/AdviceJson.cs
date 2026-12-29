using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SeaFantasySellAdvisor {
    // Strict, bounded parser for the local Python bridge. No Unity serialization
    // metadata is required; each field is mapped explicitly.
    public static class AdviceJson {
        static Dictionary<string,object> Obj(object v,string path) {
            var x=v as Dictionary<string,object>;
            if(x==null)throw new FormatException(path+" must be an object");
            return x;
        }
        static object Get(Dictionary<string,object> x,string key,string path) {
            object v; if(!x.TryGetValue(key,out v))throw new FormatException("Missing "+path+"."+key);
            return v;
        }
        static int Num(object v,string path) {
            if(!(v is int))throw new FormatException(path+" must be an integer");
            return (int)v;
        }
        static int N(Dictionary<string,object> x,string key,string path) { return Num(Get(x,key,path),path+"."+key); }
        static string Str(Dictionary<string,object> x,string key,string path) {
            var v=Get(x,key,path) as string;
            if(v==null)throw new FormatException(path+"."+key+" must be a string");
            return v;
        }
        static List<object> Arr(Dictionary<string,object> x,string key,string path,int max) {
            var v=Get(x,key,path) as List<object>;
            if(v==null || v.Count>max)throw new FormatException(path+"."+key+" invalid array");
            return v;
        }
        static int[] Ints(Dictionary<string,object> x,string key,string path,int max) {
            var arr=Arr(x,key,path,max);
            var result=new int[arr.Count];
            for(int i=0;i<result.Length;i++)result[i]=Num(arr[i],path+"."+key+"["+i+"]");
            return result;
        }
        public static FarmPin ParseFarm(string json) {
            var r=Obj(new Parser(json).Read(),"farm");
            if(N(r,"version","farm")!=1)throw new FormatException("Farm protocol version");
            int slot=N(r,"slot","farm"),rod=N(r,"rod","farm");
            if(slot<1||slot>3||rod< -1||rod>=FarmCatalog.Rods.Length)throw new FormatException("Invalid farm pin");
            var pin=new FarmPin{Slot=slot,Rod=rod};
            object v;
            if(r.TryGetValue("keepTargets",out v)){
                var targets=Arr(r,"keepTargets","farm",500);var map=new Dictionary<string,int>();
                foreach(var t in targets){
                    var row=Obj(t,"farm.keepTargets");string key=Str(row,"key","farm.keepTargets");int qty=N(row,"qty","farm.keepTargets");
                    if(qty<0||qty>1000000000||map.ContainsKey(key))throw new FormatException("Invalid keep target");
                    string[] parts=key.Split(':');int fish,mat;
                    if(parts.Length!=2||!Int32.TryParse(parts[0],out fish)||!Int32.TryParse(parts[1],out mat)||fish<0||fish>=FarmCatalog.Fish.Length||!Array.Exists(FarmCatalog.Fish[fish].Drops,d=>d.Slot==mat))throw new FormatException("Invalid keep target key");
                    map.Add(key,qty);
                }
                pin.KeepTargets=map;
            }
            return pin;
        }
        public static Advice Parse(string json) {
            var root=Obj(new Parser(json).Read(),"response");
            var valid=Get(root,"valid","response");
            if(!(valid is bool))throw new FormatException("response.valid must be boolean");
            var a=new Advice{valid=(bool)valid};
            if(!a.valid)return a;
            a.version=N(root,"version","response"); a.slot=N(root,"slot","response");
            a.mode=Str(root,"mode","response"); a.signature=Str(root,"signature","response");
            if(a.version!=1 || a.slot<1 || a.slot>3 || (a.mode!="conservative"&&a.mode!="aggressive") || String.IsNullOrEmpty(a.signature))
                throw new FormatException("Unsupported advisor version, slot or mode");
            var rows=Arr(root,"rows","response",300);
            a.rows=new AdviceRow[rows.Count];
            for(int i=0;i<rows.Count;i++) {
                var p="rows["+i+"]"; var r=Obj(rows[i],p);
                a.rows[i]=new AdviceRow{key=Str(r,"key",p),name=Str(r,"name",p),owned=N(r,"owned",p),keep=N(r,"keep",p),
                    sell=N(r,"sell",p),gain=N(r,"gain",p),unitPrice=N(r,"unitPrice",p)};
            }
            var c=Obj(Get(root,"context","response"),"context");
            a.context=new SaveContext{rod=N(c,"rod","context"),quest=N(c,"quest","context"),craft=N(c,"craft","context"),
                sub=Ints(c,"sub","context",10000),hook=Ints(c,"hook","context",6)};
            if(a.context.hook.Length!=6)throw new FormatException("context.hook must contain 6 values");
            var rods=Arr(c,"rods","context",10000);
            a.context.rods=new RodCount[rods.Count];
            var ids=new HashSet<int>();
            for(int i=0;i<rods.Count;i++) {
                var p="context.rods["+i+"]"; var r=Obj(rods[i],p);
                var id=N(r,"id",p); var num=N(r,"num",p);
                if(!ids.Add(id)||num<0)throw new FormatException("Invalid rod count entry");
                a.context.rods[i]=new RodCount{id=id,num=num};
            }
            object h;
            if(root.TryGetValue("hook",out h)) {
                var hc=Obj(h,"hook");
                var cfg=new HookConfig{focus=Str(hc,"focus","hook"),goldReserve=N(hc,"goldReserve","hook")};
                if(!HookPolicy.Weights.ContainsKey(cfg.focus)||cfg.goldReserve<0)throw new FormatException("Invalid hook configuration");
                var rs=Arr(hc,"reserves","hook",500); cfg.reserves=new HookReserve[rs.Count];
                var keys=new HashSet<string>();
                for(int i=0;i<rs.Count;i++){var r=Obj(rs[i],"hook.reserves");var k=Str(r,"key","hook.reserves");var n=N(r,"qty","hook.reserves");if(n<0||!keys.Add(k))throw new FormatException("Invalid hook reserve");cfg.reserves[i]=new HookReserve{key=k,qty=n};}
                a.hook=cfg;
            }
            return a;
        }
        sealed class Parser {
            readonly string s; int pos;
            public Parser(string input) {
                if(String.IsNullOrEmpty(input)||input.Length>262144)throw new FormatException("Invalid JSON response size");
                s=input;
            }
            FormatException Bad(){return new FormatException("Malformed JSON at character "+pos);}
            void WS(){while(pos<s.Length&&(s[pos]==' '||s[pos]=='\t'||s[pos]=='\r'||s[pos]=='\n'))pos++;}
            bool Eat(char c){WS(); if(pos<s.Length&&s[pos]==c){pos++;return true;}return false;}
            void Need(char c){if(!Eat(c))throw Bad();}
            bool Match(string t){if(pos+t.Length>s.Length || String.CompareOrdinal(s,pos,t,0,t.Length)!=0)return false;pos+=t.Length;return true;}
            public object Read(){var v=Val(0);WS();if(pos!=s.Length)throw Bad();return v;}
            object Val(int depth) {
                if(depth>24)throw Bad();WS();
                if(pos>=s.Length)throw Bad();
                char ch=s[pos];
                if(ch=='{') {
                    pos++; var d=new Dictionary<string,object>(StringComparer.Ordinal);
                    if(Eat('}'))return d;
                    do { WS(); var k=StringVal();Need(':');if(d.ContainsKey(k))throw Bad();d.Add(k,Val(depth+1)); } while(Eat(','));
                    Need('}');return d;
                }
                if(ch=='[') {
                    pos++;var a=new List<object>();if(Eat(']'))return a;
                    do {a.Add(Val(depth+1));if(a.Count>10000)throw Bad();}while(Eat(','));
                    Need(']');return a;
                }
                if(ch=='"')return StringVal();
                if(Match("true"))return true;
                if(Match("false"))return false;
                if(Match("null"))return null;
                if(ch=='-'||(ch>='0'&&ch<='9'))return Number();
                throw Bad();
            }
            bool Digit(){return pos<s.Length&&s[pos]>='0'&&s[pos]<='9';}
            object Number(){
                int start=pos;bool fractional=false;
                if(s[pos]=='-')pos++;
                if(!Digit())throw Bad();
                if(s[pos]=='0')pos++;else while(Digit())pos++;
                if(pos<s.Length&&s[pos]=='.'){fractional=true;pos++;if(!Digit())throw Bad();while(Digit())pos++;}
                if(pos<s.Length&&(s[pos]=='e'||s[pos]=='E')){fractional=true;pos++;if(pos<s.Length&&(s[pos]=='+'||s[pos]=='-'))pos++;if(!Digit())throw Bad();while(Digit())pos++;}
                string str=s.Substring(start,pos-start);int n;
                if(!fractional&&Int32.TryParse(str,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out n))return n;
                double d; if(!Double.TryParse(str,NumberStyles.Float,CultureInfo.InvariantCulture,out d)||Double.IsInfinity(d)||Double.IsNaN(d))throw Bad();
                return d;
            }
            string StringVal(){
                if(pos>=s.Length||s[pos++]!='"')throw Bad();
                var sb=new StringBuilder();
                while(pos<s.Length) {
                    char c=s[pos++];if(c=='"')return sb.ToString();
                    if(c<32)throw Bad();
                    if(c!='\\'){sb.Append(c);continue;}
                    if(pos>=s.Length)throw Bad();
                    c=s[pos++];
                    switch(c){
                        case '"':case '\\':case '/':sb.Append(c);break;
                        case 'b':sb.Append('\b');break;case 'f':sb.Append('\f');break;
                        case 'n':sb.Append('\n');break;case 'r':sb.Append('\r');break;case 't':sb.Append('\t');break;
                        case 'u':ushort code;if(pos+4>s.Length||!UInt16.TryParse(s.Substring(pos,4),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out code))throw Bad();pos+=4;sb.Append((char)code);break;
                        default:throw Bad();
                    }
                }
                throw Bad();
            }
        }
    }
}
