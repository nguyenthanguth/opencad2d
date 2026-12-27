using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Closed 3D solids as AutoCAD 2021 wrote them saving R2000: a box from (-10, -10, -5) to (10, 10, 5) and a cylinder of
    /// radius 5 and height 30 standing at (100, 0).
    /// </summary>
    internal static class SolidSamples
    {
        internal static readonly string[] Box =
        {
            @"koo nnm n o         ",
            @"ni ^ *+0;:,4 ^ *+0\^ [ mo ^ LR mmiqoqoqijjlj QK o  ",
            @"mjqlfffffffffffffgjg fqfffffffffffffffjkh:roh nqooooooooooooooooli:rno ",
            @"=0;& {rn {n {rn {m |",
            @"3*2/ {rn {rn {l {o |",
            @"+->1,90-2 {rn n o o o n o o o n o o o n 10@-0+>+: 10@-:93:<+ 10@,7:>- |",
            @",7:33 {rn {rn {rn {k {rn {n |",
            @"9><: {j {i {h {l {rn {g 90-(>-; ,6183: |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {k n n n o |",
            @"9><: {f {no {nn {l {rn {nm -:):-,:; ,6183: |",
            @"300/ {rn {rn {nl {k |",
            @"/3>1:r,*-9><: {rn o o j o o n n o o 90-(>-;@) V V V V |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {i n n m o |",
            @"9><: {nk {nj {ni {l {rn {nh -:):-,:; ,6183: |",
            @"300/ {rn {rn {ng {i |",
            @"/3>1:r,*-9><: {rn o o rj o o n n o o 90-(>-;@) V V V V |",
            @"<0:;8: {rn {nf {mo {mn {mm 90-(>-; {h {rn |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {no n n l o |",
            @"9><: {ml {mk {mj {l {rn {mi -:):-,:; ,6183: |",
            @"300/ {rn {rn {mh {no |",
            @"/3>1:r,*-9><: {rn o rno o o n ro ro o n 90-(>-;@) V V V V |",
            @"<0:;8: {rn {mg {mf {lo {ln 90-(>-; {nn {rn |",
            @"<0:;8: {rn {lm {nl {ll {lk 90-(>-; {h {rn |",
            @"<0:;8: {rn {nl {lm {lj {li 90-(>-; {h {rn |",
            @"<0:;8: {rn {lh {lg {nl {mm -:):-,:; {lf {rn |",
            @":;8: {ko {kn {km {mn {kl 90-(>-; |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {nj n n i o |",
            @"9><: {kk {kj {ki {l {rn {kh -:):-,:; ,6183: |",
            @"300/ {rn {rn {kg {nj |",
            @"/3>1:r,*-9><: {rn rno o o n o o o o rn 90-(>-;@) V V V V |",
            @"<0:;8: {rn {kf {lj {jo {jn 90-(>-; {ni {rn |",
            @"<0:;8: {rn {jm {ng {kf {jl 90-(>-; {nn {rn |",
            @"<0:;8: {rn {ng {jm {jk {jj 90-(>-; {nn {rn |",
            @"<0:;8: {rn {lg {lh {ng {ln -:):-,:; {lf {rn |",
            @":;8: {ji {jh {jg {lo {jf 90-(>-; |",
            @"<0:;8: {rn {mo {nf {io {in 90-(>-; {h {rn |",
            @"<0:;8: {rn {im {il {nf {lk -:):-,:; {ki {rn |",
            @":;8: {ik {km {ij {ll {ii 90-(>-; |",
            @"<0:;8: {rn {mh {ih {mo {li -:):-,:; {ni {rn |",
            @":;8: {ig {if {kn {lj {ho 90-(>-; |",
            @"<0:;8: {rn {lo {mn {ih {hn 90-(>-; {lf {rn |",
            @"<0:;8: {rn {mn {lo {im {hm -:):-,:; {lf {rn |",
            @"300/ {rn {rn {lh {kj |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {mm n n mk o |",
            @"):-+:' {hl {mm {hk |",
            @"):-+:' {hj {mm {hi |",
            @",+->687+r<*-): {rn no o j o n o V V |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {mk n n nm o |",
            @"9><: {hh {rn {lf {l {rn {hg -:):-,:; ,6183: |",
            @"300/ {rn {rn {im {mk |",
            @"/3>1:r,*-9><: {rn o no o o rn o o o rn 90-(>-;@) V V V V |",
            @"<0:;8: {rn {hf {io {il {go 90-(>-; {mj {rn |",
            @"<0:;8: {rn {ih {mh {mg {jl -:):-,:; {ni {rn |",
            @"<0:;8: {rn {io {hf {mh {jn -:):-,:; {mj {rn |",
            @":;8: {gn {if {gm {jo {gl 90-(>-; |",
            @"<0:;8: {rn {mf {mg {hf {gk 90-(>-; {nn {rn |",
            @":;8: {gj {jg {gm {kf {gi 90-(>-; |",
            @"<0:;8: {rn {il {im {mf {jj -:):-,:; {ki {rn |",
            @":;8: {gh {gg {jh {jk {gf 90-(>-; |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {ln n n mn o |",
            @"):-+:' {fo {ln {fn |",
            @"):-+:' {fm {hn {fl |",
            @",+->687+r<*-): {rn no o rj o rn o V V |",
            @"<0:;8: {rn {kg {jo {lm {in -:):-,:; {mj {rn |",
            @":;8: {fk {ij {if {io {fj 90-(>-; |",
            @"<0:;8: {rn {jk {ll {lg {hm 90-(>-; {ki {rn |",
            @"<0:;8: {rn {ll {jk {kg {go -:):-,:; {ki {rn |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {lk n n ni o |",
            @"):-+:' {fi {lk {fh |",
            @",+->687+r<*-): {rn o no j rn o o V V |",
            @"<0:;8: {rn {lj {kf {lh {hn -:):-,:; {ni {rn |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {li n n j o |",
            @"):-+:' {fg {in {ff |",
            @",+->687+r<*-): {rn o rno j n o o V V |",
            @":;8: {noo {kn {jg {lh {non 90-(>-; |",
            @":;8: {nom {km {jh {lg {nol 90-(>-; |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {kn n n mj o |",
            @"/061+ {rn no rno j |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {km n n mi o |",
            @"/061+ {rn no no j |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {kj n n ng o |",
            @"/3>1:r,*-9><: {rn no o o rn o o o ro n 90-(>-;@) V V V V |",
            @"<0:;8: {rn {jo {kg {jm {gk -:):-,:; {mj {rn |",
            @":;8: {nok {ij {gg {il {noj 90-(>-; |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {jn n n f o |",
            @"):-+:' {noi {gk {noh |",
            @",+->687+r<*-): {rn rno rno o o o rn V V |",
            @":;8: {nog {gm {gg {hf {nof 90-(>-; |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {jl n n k o |",
            @",+->687+r<*-): {rn o rno rj rn o o V V |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {jj n n nl o |",
            @"):-+:' {nno {jj {nnn |",
            @",+->687+r<*-): {rn o no rj n o o V V |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {jh n n mm o |",
            @"/061+ {rn no no rj |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {jg n n mo o |",
            @"/061+ {rn no rno rj |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {in n n no o |",
            @",+->687+r<*-): {rn rno o j o rn o V V |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {ij n n nh o |",
            @"/061+ {rn rno no j |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {if n n nn o |",
            @"/061+ {rn rno rno j |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {hn n n nf o |",
            @",+->687+r<*-): {rn no rno o o o rn V V |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {hm n n ml o |",
            @",+->687+r<*-): {rn no no o o o rn V V |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {go n n nj o |",
            @",+->687+r<*-): {rn rno no o o o rn V V |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {gm n n g o |",
            @"/061+ {rn rno rno rj |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {gk n n h o |",
            @",+->687+r<*-): {rn rno o rj o n o V V |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {gg n n nk o |",
            @"/061+ {rn rno no rj |",
        };

        internal static readonly string[] Cylinder =
        {
            @"koo ll n o          ",
            @"ni ^ *+0;:,4 ^ *+0\^ [ mo ^ LR mmiqoqoqijjlj QK o  ",
            @"mjqlfffffffffffffgjg fqfffffffffffffffjkh:roh nqooooooooooooooooli:rno ",
            @"=0;& {rn {n {rn {m |",
            @"3*2/ {rn {rn {l {o |",
            @"+->1,90-2 {rn n o o o n o o o n noo o nj n 10@-0+>+: 10@-:93:<+ 10@,7:>- |",
            @",7:33 {rn {rn {rn {k {rn {n |",
            @"9><: {j {i {h {l {rn {g 90-(>-; ,6183: |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {k n m n o |",
            @"9><: {f {no {nn {l {rn {nm 90-(>-; ,6183: |",
            @"300/ {rn {nl {nk {k |",
            @"<01:r,*-9><: {rn o o o o o n j o o n V V o n j 90-(>-; V V V V |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {i n m m o |",
            @"9><: {nj {rn {ni {l {rn {nh 90-(>-; ,6183: |",
            @"300/ {rn {rn {ng {i |",
            @"/3>1:r,*-9><: {rn o o rnj o o rn rn o o 90-(>-;@) V V V V |",
            @"300/ {rn {rn {nf {k |",
            @"<0:;8: {rn {nk {nk {ng {mo -:):-,:; {h {rn |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {no n m j o |",
            @"300/ {rn {rn {mn {no |",
            @"/3>1:r,*-9><: {rn o o nj o o n n o o 90-(>-;@) V V V V |",
            @"<0:;8: {rn {ng {ng {nk {mo 90-(>-; {nn {rn |",
            @"<0:;8: {rn {nf {nf {mn {mm -:):-,:; {nl {rn |",
            @":;8: {ml {mk {mk {ng {mj 90-(>-; |",
            @"<0:;8: {rn {mn {mn {nf {mm 90-(>-; {ni {rn |",
            @":;8: {mi {mh {mh {mn {mg 90-(>-; |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {mo n m l o |",
            @"):-+:' {mf {mo {lo |",
            @":336/,:r<*-): {rn o o rnj o o rn j o o n V V |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {mm n m i o |",
            @"):-+:' {ln {mm {lm |",
            @":336/,:r<*-): {rn o o nj o o n j o o n V V |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {mk n m k o |",
            @"/061+ {rn j o rnj |",
            @"/:-,*=:1+r><>;L036;W6,+0-&r>++-6= {rn {rn {rn {mh n m h o |",
            @"/061+ {rn j o nj |",
        };

        // A REGION bounded by one closed spline, from (3400, 0) through (3410, 12), (3422, 0) and (3410, -6).
        internal static readonly string[] SplineRegion =
        {
            @"koo nn n o          ",
            @"ni ^ *+0;:,4 ^ *+0\^ [ mo ^ LR mmiqoqoqijjlj QK o  ",
            @"mjqlfffffffffffffgjg fqfffffffffffffffjkh:roh nqooooooooooooooooli:rno ",
            @"=0;& {rn {n {rn {rn |",
            @"3*2/ {rn {rn {m {o |",
            @",7:33 {rn {rn {rn {l {rn {n |",
            @"9><: {rn {rn {k {m {rn {j -:):-,:; ;0*=3: 0*+ |",
            @"300/ {rn {rn {i {l |",
            @"/3>1:r,*-9><: {rn lkofqfhoflonngoljjk mqniolgglhiogikojlmh o ro ro rn rn o o 90-(>-;@) V V V V |",
            @"<0:;8: {rn {i {i {rn {h -:):-,:; {k {rn |",
            @":;8: {rn {g {g {i {f 90-(>-; |",
            @"):-+:' {rn {h {no |",
            @"61+<*-):r<*-): {rn 90-(>-; $ :'><+<*- 1*=, l /:-60;6< j ",
            @" o l njqimokffljngnllohfj n lmqjfnoimnoomfokklkg n kiqoohkiffijmgfngmln n jhqiiflhlhjkfhfhghlj l ",
            @" lkoo o o ",
            @" lkooqolmnmkfgfhgglhm jqmoihlkonklkjkgolll o ",
            @" lkofqkgfkknjgngjhjfn ngqfhmlghmlihkfklhmg o ",
            @" lkmgqlgkfogmmkjhghfk roqflhgnmngfmjjfjgnoil o ",
            @" lknoqgjnmmmknkkgfmjh rgqnjomfhnglkmjgngijf o ",
            @" llffqfhionimmjnohhkm rlqgghmmhmhjmhiklmfh o ",
            @" lkoo o o ",
            @" o ",
            @" ",
            @" 1*33@,*-9><: ",
            @" 1*33@,*-9><: ",
            @" 1*33=, ",
            @" 1*33=, ",
            @" V V ",
            @" o ",
            @" n o ",
            @" l njqimokffljngnllohfj lmqjfnoimnoomfokklkg kiqoohkiffijmgfngmln ",
            @" Y n Y o "" V V |",
            @"/061+ {rn lkoo o o |",
        };

        /// <summary>A drawing of R2000 with a 3DSOLID of each of the samples given, in their order, on layer 0.</summary>
        internal static DxfDatabase Drawing(params string[][] samples) => Drawing("3DSOLID", samples);

        /// <summary>The same with entities of the type given.</summary>
        internal static DxfDatabase Drawing(string type, string[][] samples)
        {
            string text = new DxfDatabase("AC1015").ToText().Replace("\r\n", "\n");
            var records = new StringBuilder();

            for (int i = 0; i < samples.Length; i++)
            {
                records.Append("  0\n").Append(type).Append("\n  5\n").Append((0x500 + i).ToString("X"));
                records.Append("\n100\nAcDbEntity\n  8\n0\n100\nAcDbModelerGeometry\n 70\n     1\n");

                foreach (string line in samples[i])
                {
                    records.Append("  1\n").Append(line).Append('\n');
                }
            }

            const string Entities = "\nENTITIES\n";
            int at = text.IndexOf(Entities, StringComparison.Ordinal) + Entities.Length;
            return DxfDatabase.Parse(text.Insert(at, records.ToString()));
        }
    }
}
