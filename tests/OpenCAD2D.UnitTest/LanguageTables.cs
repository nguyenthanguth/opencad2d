using System.Text;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words the language tests add to the app's own: keys that begin with "test.", which no text of the app has.
    /// </summary>
    internal static class LanguageTables
    {
        private static readonly object Gate = new object();
        private static bool _added;

        public static byte[] Bytes(string json) => new UTF8Encoding(false).GetBytes(json);

        public static void Add()
        {
            lock (Gate)
            {
                if (_added)
                {
                    return;
                }

                CadTexts.Add(
                    "en",
                    Bytes(
                        "{\"test.plain\":\"Layer\",\"test.same.a\":\"Open\",\"test.same.b\":\"Open\","
                            + "\"test.in\":\"{0} in {1}\",\"test.number\":\"Length = {0:0.00}\","
                            + "\"test.object.one\":\"{0} object\",\"test.object.other\":\"{0} objects\","
                            + "\"test.found.one\":\"One object found on {1}\",\"test.found.other\":\"{0} objects found on {1}\","
                            + "\"test.next\":\"Specify next point or {options}\","
                            + "\"test.zoom\":\"Enter a scale factor or {options} {default}\","
                            + "\"test.first\":\"Specify first point\",\"test.brace\":\"Type {{ to start\","
                            + "\"test.code\":\"Type {0} or { to start\"}"
                    )
                );
                CadTexts.Add(
                    "vi",
                    Bytes(
                        "{\"test.plain\":\"Lớp\",\"test.same.a\":\"Mở\",\"test.same.b\":\"Đang mở\","
                            + "\"test.in\":\"{1} chứa {0}\",\"test.number\":\"Dài = {0:0.00}\","
                            + "\"test.object.other\":\"{0} đối tượng\","
                            + "\"test.found.other\":\"Thấy {0} đối tượng trên {1}\","
                            + "\"test.next\":\"Chỉ điểm tiếp theo hoặc {options}\","
                            + "\"test.zoom\":\"Nhập hệ số tỉ lệ hoặc {options} {default}\","
                            + "\"test.first\":\"Chỉ điểm đầu\",\"test.brace\":\"Gõ {{ để bắt đầu\","
                            + "\"test.code\":\"Gõ {0} hoặc { để bắt đầu\"}"
                    )
                );
                CadTexts.Add(
                    "ru",
                    Bytes(
                        "{\"test.object.one\":\"{0} объект\",\"test.object.few\":\"{0} объекта\","
                            + "\"test.object.many\":\"{0} объектов\"}"
                    )
                );
                CadTexts.Add(
                    "de",
                    Bytes(
                        "{\"test.plain\":\"\",\"test.in\":\"{0} nur\",\"test.number\":\"Länge = {0:0.00} {3}\","
                            + "\"test.same.a\":\"Öffnen {\",\"test.next\":\"Nächsten Punkt angeben\","
                            + "\"test.object.one\":\"Ein Objekt\",\"test.object.other\":\"Objekte\","
                            + "\"test.unknown\":\"Fremd\"}"
                    )
                );
                _added = true;
            }
        }
    }
}
