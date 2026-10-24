using LangStudio.Core.Models;

namespace LangStudio.Core.Grammar;

public static partial class BuiltInGrammar
{
    private static IEnumerable<GrammarItem> English()
    {
        const Lang L = Lang.En;

        yield return G(L, "EN-PRES-PERF", "現在完了形", "時制・相", "中級",
            "w:have|has|'ve *{0,2} t:pp\nw:'s *{0,1} w:been|gone|done|got|finished",
            "た|ている|てある|たことがある|てしまった|ことがある|ばかり|もう|まだ|ずっと",
            "have / has + 過去分詞で、過去の出来事が「今」につながっていることを表す。",
            "「完了（もう〜した）」「経験（〜したことがある）」「継続（ずっと〜している）」「結果（〜してしまって今もそうだ）」の 4 つの用法がある。過去形が過去の一点の出来事を今と切り離して述べるのに対し、現在完了は視点が「今」にある。そのため yesterday や last year のような過去の一点を示す語とは原則として一緒に使わない。",
            "古英語の時代には「have + 目的語 + 過去分詞」（例: ic hæbbe þone fisc gefangenne＝その魚を捕らえられた状態で持っている）という所有の構文で、過去分詞は目的語を説明する形容詞のような働きだった。「〜した状態のものを持っている」という意味が「〜し終えている」に薄まり、中英語の時代に have が助動詞として固まって目的語の前に移った（文法化）。また come・go など移動の動詞は長く be を使い（He is come）、18〜19 世紀ごろまでに have にほぼ統一された。ドイツ語・フランス語にも「持つ」＋過去分詞の完了形があり、西ヨーロッパの言語に共通する発達とされる。",
            "日本語には完了専用の形が無いので、文脈で「〜した」「〜したことがある」「ずっと〜している」「〜してしまった」を選ぶ。for / since があれば継続、ever / never / before があれば経験、just / already / yet があれば完了と見当を付けるとよい。",
            "I have finished my homework.", "宿題はもう終わらせた。",
            Wp + "|Present perfect|English", Wp + "|Present perfect|Etymology");

        yield return G(L, "EN-PAST-PERF", "過去完了形", "時制・相", "中級",
            "w:had|'d *{0,2} t:pp",
            "ていた|てしまっていた|た後|もう|すでに|た",
            "had + 過去分詞で、過去のある時点よりさらに前のこと（大過去）や、その時点までの完了・経験・継続を表す。",
            "「駅に着いたとき、電車はもう出ていた」のように、過去の 2 つの出来事の前後関係をはっきりさせるときに使う。物語では時間をさかのぼる合図になる。",
            "現在完了と同じ「have + 過去分詞」の構文の have を過去形 had にしたもの。現在完了が「今」を基準にするのに対し、基準点を過去に移した形で、仕組みは現在完了の発達（文法化）と一体である。",
            "日本語では「（もう）〜していた」「〜した後だった」のように、基準の時点を補って訳すと前後関係が伝わる。単に「〜した」と訳すと時間の差が消えることがある。",
            "The train had left when I arrived.", "私が着いたとき、電車はもう出てしまっていた。",
            Wp + "|Pluperfect|English");

        yield return G(L, "EN-PASSIVE", "受動態", "態", "初級",
            "l:be *{0,2} t:pp\nl:get t:pp",
            "れる|られる|される|された|れた|られた|てある|による|によって",
            "be + 過去分詞で「〜される」。動作を受ける側を主語にする。",
            "動作をする人（行為者）は by 〜 で示すが、分からない・言う必要がない・言いたくないときは省く。英語の受動態の多くは by 句を持たない。何を主語にするかで、話の焦点（何について話しているか）を選ぶ手段でもある。",
            "古英語では beon / wesan（be）と weorþan（「〜になる」、ドイツ語の werden と同系）の 2 つの助動詞が過去分詞と組み合わさって受動を表した。weorþan は中英語の時代に使われなくなり、be だけが残った。get を使う受動（get hurt など）は近代英語期に広がった比較的新しい形で、変化や被害の意味合いが強い。",
            "日本語の「〜される」をそのまま使うと硬くなることが多い。「〜が建てられた」より「〜ができた」のように、能動や自動詞（できる・見つかる・決まる）に言い換えると自然になる。日本語の受身は「迷惑」の意味（雨に降られた）を持ちやすい点も英語と違う。",
            "This bridge was built in 1900.", "この橋は 1900 年に建てられた。",
            Wp + "|English passive voice|", Wp + "|English passive voice|Get passive");

        yield return G(L, "EN-PROG", "進行形", "時制・相", "初級",
            "l:be *{0,1} t:ing",
            "ている|ているところ|ていた|つつある|最中",
            "be + -ing で、ある時点で動作が進行中であること（〜している最中）を表す。",
            "一時的な状態や、近い未来の予定（I'm leaving tomorrow）にも使う。know・like・want のような状態を表す動詞はふつう進行形にしない（I am knowing は不自然）。",
            "起源には諸説ある。古英語の「beon + 現在分詞（-ende）」の構文から来たとする説と、「be on + 動名詞」（He was on hunting → He was a-hunting → He was hunting）の前置詞が弱まって消えたとする説があり、両者が合流したとも考えられている。現在のように頻繁に使われるようになったのは近代英語期以降で、受動の進行形（The house is being built）は 18 世紀末に現れ、当時は新しすぎる言い方として批判された。",
            "日本語の「〜ている」は進行（今食べている）だけでなく結果の状態（窓が開いている・結婚している）も表すので、英語の進行形と 1 対 1 にはならない。逆に英語の現在完了や単純形が「〜ている」になることも多い。",
            "She is reading a book now.", "彼女は今、本を読んでいる。",
            Wp + "|Continuous and progressive aspects|Origin", Wp + "|Continuous and progressive aspects|Use");

        yield return G(L, "EN-GOING-TO", "be going to（未来）", "時制・相", "初級",
            "l:be *{0,1} w:going w:to t:verb\nw:gonna",
            "つもり|予定|しそう|そうだ|だろう|ところ",
            "be going to + 動詞の原形で「〜するつもりだ」「〜しそうだ」。すでに決めている予定や、今の兆候から見える未来を表す。",
            "will がその場で決めた意志や単純な予測を表すのに対し、be going to は「すでにそちらへ向かっている」感覚がある。くだけた話し言葉では gonna と縮まる。",
            "もともとは文字どおり「〜するために（どこかへ）行くところだ」という移動の表現（go + 目的の to 不定詞）。場所を言う必要がなくなり、「〜しに向かっている」→「〜することになっている」→「〜するだろう」と、空間の意味が時間の意味に広がって未来の表現になった。15 世紀末に生まれたとされ、1483 年の出版物に早い例がある。文法化の代表例として知られ、フランス語の aller + 不定詞（je vais partir）など、「行く」が未来の表現になる変化は多くの言語で起きている。",
            "「〜するつもりだ」「〜する予定だ」「今にも〜しそうだ」を文脈で選ぶ。天気など話し手の意志と関係ないもの（It's going to rain）は「〜しそうだ」。",
            "It is going to rain.", "雨が降りそうだ。",
            Wp + "|Going-to future|Origin", Wp + "|Going-to future|Usage");

        yield return G(L, "EN-WILL", "will / shall（未来・意志）", "時制・相", "初級",
            "w:will|'ll|shall *{0,2} t:verb",
            "だろう|でしょう|つもり|します|しよう|ましょう",
            "will + 動詞の原形で、未来の予測や、話し手のその場での意志（〜しよう）を表す。",
            "英語には未来形という活用形が無く、will・be going to・現在進行形・単純現在など複数の手段で未来を表す。will は「意志」と「予測」の両方の意味を持つ。",
            "古英語の willan は「望む・欲する」という意味の本動詞だった（ドイツ語の wollen「〜したい」と同系）。「〜したい」→「〜するつもりだ」→「〜するだろう」と意味が薄まって未来の助動詞になった。shall も古英語 sculan「（借りがあって）〜しなければならない」から来ており、義務の意味から未来に転じた。どちらも文法化の典型例。",
            "日本語の動詞の終止形（〜する）はそのまま未来を表せるので、will を毎回「〜だろう」と訳す必要はない。主語が I / we のときは「〜します」「〜しよう」と意志で訳すと自然なことが多い。",
            "I will call you tomorrow.", "明日電話します。",
            Wp + "|English modal auxiliary verbs|Will and would", Wp + "|English verbs|Future and conditional");

        yield return G(L, "EN-MODAL", "法助動詞（can / may / must / should）", "法", "初級",
            "w:can|could|may|might|must|should *{0,2} t:verb",
            "できる|かもしれない|ねばならない|なければならない|べき|てもよい|てもいい|はずだ|ちがいない",
            "動詞の前に置いて、可能・許可・推量・義務など、話し手の判断を加える。",
            "法助動詞の後ろは必ず動詞の原形が来る。主語が he / she でも -s が付かない（he cans とは言わない）、to が付かない（must to go とは言わない）、2 つ重ねない（will can とは言わない）など、普通の動詞と違う振る舞いをする。",
            "can・may・must・shall などは、古英語の「過去現在動詞」（preterite-present verbs）という特殊な動詞の生き残りである。もとの過去形が現在の意味で使われるようになった動詞で、そのため過去形の活用の性質（3 人称単数に -s が付かない）を今も受け継いでいる。can は cunnan「知っている・やり方を心得ている」、may は magan「力がある」、must は mōtan「〜してよい／〜しなければならない」の過去形 mōste から来ており、意味も「能力・力」から「可能性・推量」へ広がった。",
            "日本語では「〜できる」「〜かもしれない」「〜しなければならない」「〜すべきだ」「〜してもいい」と文末で表すので、英語（動詞の前）と位置が逆になる。could・might は過去形でも「過去」ではなく「控えめ・可能性が低い」の意味で使われることが多い。",
            "You must finish this today.", "今日中にこれを終えなければならない。",
            Wp + "|English modal auxiliary verbs|Etymology", Wp + "|Germanic verbs|Preterite-presents");

        yield return G(L, "EN-DO-SUPPORT", "do による疑問文・否定文", "文の種類", "初級",
            "w:do|does|did w:n't|not\n^ w:do|does|did t:pron/t:noun/t:det",
            "ない|ません|か|ですか|ますか",
            "一般動詞の文で疑問文・否定文を作るとき、助動詞 do / does / did を補う。",
            "be 動詞や法助動詞はそれ自身を前に出したり not を付けたりできるが、一般動詞は do を借りて疑問・否定を作る（Do you know? / I don't know）。時制と 3 人称単数の -s は do の側に移り、本動詞は原形になる。",
            "中英語までは一般動詞もそのまま主語の前に出したり（Know you him?）、not を後ろに付けたり（I know not）できた。15〜16 世紀ごろから意味の軽い do を使う言い方が広がり、17〜18 世紀に疑問文・否定文では do を使う形に定まった。シェイクスピアの作品には両方の言い方が混在している。このように do で支える仕組みは世界の言語の中でも珍しく、英語の特徴の一つとされる。",
            "日本語では否定は文末の「〜ない」、疑問は文末の「〜か」で表すので、do に当たる語は訳に出ない。訳では do を気にせず、本動詞と文末の形に注目するとよい。",
            "Do you like coffee?", "コーヒーは好きですか。",
            Wp + "|Do-support|Origins", Wp + "|Do-support|In questions");

        yield return G(L, "EN-THERE-BE", "There is / are（存在文）", "文の種類", "初級",
            "w:there l:be",
            "がある|がいる|あります|います|あった|いた",
            "There is / are 〜 で「〜がある・いる」。初めて話題に出すものの存在を伝える。",
            "本当の主語は be 動詞の後ろの名詞で、be 動詞はその名詞の数に合わせる（There is a book / There are books）。すでに話に出たもの・特定のもの（the book）にはふつう使わない。",
            "there はもともと「そこに」という場所の副詞。場所を示す働きが薄まって、主語の位置を埋める形式的な語に変わった。英語は語順で主語・目的語を区別する言語になったため、新しい情報（存在するもの）を文の後ろに置きつつ主語の位置を空けないように there が使われる、と説明される。",
            "日本語の「〜がある・いる」に当たる。there を「そこに」と訳さないこと。生き物なら「いる」、物なら「ある」と、日本語は存在するものの種類で動詞を使い分ける点も違う。",
            "There is a cat under the table.", "テーブルの下に猫がいる。",
            Wp + "|Dummy pronoun|Existential there", Wp + "|Existential clause|Formation");

        yield return G(L, "EN-RELATIVE", "関係代名詞（who / which / that）", "節", "中級",
            "t:noun/t:pron w:who|whom|whose|which\nt:noun w:that t:pron/t:det/t:verb",
            "",
            "who / which / that などで名詞の後ろに節（主語・動詞を含むまとまり）を続け、その名詞を詳しく説明する。",
            "英語は「名詞 → 後ろから説明」（the man who lives here）、日本語は「説明 → 名詞」（ここに住んでいる男）と、修飾の向きが逆になる。人には who、物には which、どちらにも that を使う。目的語になる関係代名詞はよく省略される（the book (that) I bought）。",
            "古英語では関係詞として þe（形の変わらない語）や指示詞 se・sēo・þæt が使われた。that はこの指示詞 þæt の系統である。who・which はもともと疑問詞で、中英語期に関係詞としても使われるようになった（which が先に広まり、人を指す who はそれより遅れて定着したとされる）。疑問詞を関係詞に転用したのは、フランス語・ラテン語の影響とも言われる。",
            "訳すときは関係節を名詞の前に回す（前置修飾）。長い関係節や、コンマの付いた関係節（非制限用法）は「〜で、その人は…」と 2 文に分けて訳すと読みやすい。",
            "I know the man who lives here.", "ここに住んでいる男性を知っている。",
            Wp + "|English relative clauses|Overview");

        yield return G(L, "EN-TO-INF", "to 不定詞", "準動詞", "初級",
            "w:to t:verb+base",
            "ために|こと|ための|ように|には|たい",
            "to + 動詞の原形で、名詞（〜すること）・形容詞（〜するための）・副詞（〜するために）の働きをする。",
            "want to・decide to のように動詞の目的語になったり、something to drink のように名詞を後ろから説明したり、目的（〜するために）・感情の原因（glad to see you）を表したりと用途が広い。",
            "古英語の不定詞は -an という語尾（drincan「飲む」）で、それとは別に前置詞 tō + 不定詞の与格形（tō drincenne「飲むために」）という目的を表す形があった。語尾が弱まって消えていくにつれ、目的の意味を持っていた to が「不定詞の目印」として一般化した。今でも to 不定詞に「方向・目的」の感じが残るのはこのためと説明される。",
            "文中の役割で「〜すること」「〜するための」「〜するために」「〜して（うれしい）」を訳し分ける。日本語では目的の「〜ために」が文の前の方に来ることが多い。",
            "I want to study English.", "英語を勉強したい。",
            Wp + "|Infinitive|English");

        yield return G(L, "EN-GERUND", "動名詞（-ing）", "準動詞", "初級",
            "^ t:ing\nt:prep t:ing\nl:enjoy|finish|stop|like|love|start|keep|mind|avoid t:ing",
            "こと|の",
            "動詞に -ing を付けて名詞として使う形（〜すること）。主語・目的語・前置詞の後ろに置ける。",
            "前置詞の後ろには to 不定詞を置けないので、動名詞を使う（good at swimming）。enjoy・finish・stop などは目的語に動名詞を取り、to 不定詞を取らない。",
            "古英語には動詞から名詞を作る語尾 -ung / -ing（leornung「学ぶこと」）と、現在分詞の語尾 -ende があった。中英語期に両方とも -ing にそろい、「名詞の -ing」と「分詞の -ing」が同じ形になった。その結果、動名詞が目的語を直接取る（reading books）といった動詞の性質も持つようになったと説明される。",
            "「〜すること」「〜するの」と訳す。進行形の -ing（be + -ing）と形が同じなので、前に be があるか、前置詞があるか、文頭の主語かで見分ける。",
            "Swimming is good for health.", "泳ぐことは健康によい。",
            Wp + "|-ing|Etymology and pronunciation", Wp + "|Gerund|Gerunds in English");

        yield return G(L, "EN-COMPARATIVE", "比較級・最上級", "形容詞・副詞", "初級",
            "t:cmp\nt:sup\nw:than",
            "より|もっと|最も|一番|いちばん|ほど",
            "形容詞・副詞の -er / more で「より〜」、-est / most で「最も〜」。比べる相手は than で示す。",
            "短い語は -er / -est（taller, tallest）、長い語は more / most（more beautiful）を使う。good → better → best のように形がまったく変わる語もある。",
            "-er / -est はゲルマン祖語の比較の接尾辞（*-izô / *-istaz）にさかのぼる古い語尾で、ドイツ語の -er / -st と同じ起源。一方 more / most を使う言い方は中英語期に広がり、フランス語・ラテン語から入った長い語（beautiful など）に使われることが多くなった。better / best が good と形が違うのは、別の語根（ゲルマン祖語 *batizô）から来た補充形のため。",
            "日本語の形容詞には比較の活用が無いので、「〜より…」「もっと…」「いちばん…」と語を補う。A is taller than B（A が主語）は「A は B より背が高い」と、語順もほぼ対応する。",
            "My brother is taller than me.", "兄は私より背が高い。",
            Wp + "|Degrees of comparison of adjectives and adverbs|English");

        yield return G(L, "EN-CONDITIONAL", "仮定法・条件文", "法", "中級",
            "w:if *{1,10} w:would|could|might\nw:would|could|might *{1,10} w:if\nw:if *{1,4} w:were\nw:wish *{1,4} w:were|had|could",
            "もし|なら|ば|たら|のに|だろうに",
            "if 〜 + 過去形, … would 〜 で「もし〜なら…だろうに」。現実とは違うこと・起こりそうにないことを仮定する。",
            "仮定法過去は「今の現実と違うこと」、仮定法過去完了（If I had known, I would have…）は「過去の事実と違うこと」を表す。主語が I / he でも were を使うのが伝統的な形（If I were you）。",
            "古英語には動詞の「接続法（仮定法）」という独立した活用があり、願望や仮定を表していた。活用語尾が弱まって消えるとともに接続法の形もほとんど直説法と同じになり、残ったのが were（If I were）などわずかな形である。代わりに「時制を一つ過去にずらす」ことで現実から距離を置く仕組みが仮定を表すようになった。この「過去形＝現実から遠い」という使い方は、丁寧な依頼の Could you…? / I was wondering… にも見られる。",
            "「もし〜なら…だろうに（実際はそうではない）」と、事実と反対であることが伝わるように訳す。日本語の「〜たら」「〜なら」は実現の可能性がある仮定にも使うので、「〜だったらいいのに」「〜だったろうに」と残念さを補うと英語の含みが出る。",
            "If I were rich, I would buy a house.", "もしお金持ちなら、家を買うのに。",
            Wp + "|English subjunctive|Historical change", Wp + "|English verbs|Future and conditional");

        yield return G(L, "EN-PHRASAL", "句動詞（動詞 + 副詞）", "動詞", "中級",
            "t:verb w:up|out|off|down|away|back|over\nt:verb t:pron w:up|out|off|down|away|back|over",
            "",
            "動詞 + up / out / off などの副詞（小辞）で、元の動詞から想像しにくい意味の 1 つのまとまりを作る（give up＝あきらめる）。",
            "小辞は目的語の前にも後ろにも置けるが、目的語が代名詞のときは必ず間に入れる（pick it up。pick up it とは言わない）。日常語では、ラテン語系の 1 語の動詞（tolerate, postpone）の代わりに句動詞（put up with, put off）が好まれる。",
            "古英語では方向を表す要素は主に動詞の接頭辞（ūtgān「出て行く」）として付いていた。英語の語順が「動詞 → 目的語」に固まる中英語期以降、これらが動詞の後ろに置かれる副詞（小辞）として使われることが増え、句動詞が大きく発達した。ドイツ語の分離動詞（aufstehen → Ich stehe auf）とも、ゲルマン語としての性質を共有している。",
            "1 語の日本語の動詞にまとめて訳す（give up＝あきらめる、find out＝分かる・突き止める）。up を「上へ」のように字面どおり訳すと不自然になることが多い。",
            "Don't give up.", "あきらめないで。",
            Wp + "|English phrasal verbs|Origins and analogues");

        yield return G(L, "EN-ARTICLE", "冠詞（a / an / the）", "名詞", "初級",
            "w:a|an|the",
            "",
            "名詞の前に a / an（不定冠詞）や the（定冠詞）を置いて、聞き手がその名詞を特定できるかどうかを示す。",
            "初めて話に出る・聞き手が特定できない数えられる名詞の単数には a / an、話し手と聞き手の間で「どれのことか分かる」ものには the を付ける。日本語にはこの区別をする語が無いので、英語学習で特に難しい項目の一つ。",
            "the は古英語の指示代名詞 se / sēo / þæt（「その」）が弱まり、性・格の変化を失って þe → the になったもの（that と同じ起源）。a / an は古英語の数詞 ān「1 つ」が弱まった形で、子音の前で n が落ちて a になった（one と同じ起源）。「その」「1 つの」という具体的な意味が薄まって、名詞の特定性を示す文法の部品になった文法化の例。",
            "訳ではふつう訳さない。どうしても区別を出したいときは the を「その・例の」、a を「ある・ひとつの」とするが、多用すると不自然。日本語の「は」と「が」が、the と a の区別に近い働きをすることがある（「猫がいた。その猫は…」）。",
            "I saw a cat. The cat was black.", "猫を見た。その猫は黒かった。",
            Wp + "|English articles|Etymology", Wp + "|English articles|Definite article: the, þe, ye");

        yield return G(L, "EN-PLURAL", "名詞の複数形", "名詞", "初級",
            "t:pl",
            "たち|ら|々|ども|いくつも|多くの|何|数|[0-9０-９一二三四五六七八九十]+ ?[匹冊人本枚台個つ]",
            "名詞に -s / -es を付けて複数を表す。",
            "英語は数えられる名詞の単数・複数を必ず区別する。不規則な複数形（man → men, child → children, foot → feet）もある。",
            "規則的な -s は、古英語の一部の男性名詞の複数の語尾 -as（stānas「石」）が、中英語期にほかの名詞にも広がって一般化したもの。men・feet のように母音の変わる複数は「i ウムラウト」という古い音変化の名残、oxen の -en は別の変化型（弱変化）の名残で、children は古い複数形に -en を重ねた二重の複数である。",
            "日本語は複数をふつう明示しない（「本を読んだ」は 1 冊でも何冊でもよい）。「たち」は人や生き物にしか自然に付かないので、books を「本たち」とは訳さない。必要なら「何冊もの本」「数冊の本」など数量の語で補う。",
            "She has two cats.", "彼女は猫を 2 匹飼っている。",
            Wp + "|English plurals|Irregular plurals", Wp + "|English plurals|Regular plurals");

        yield return G(L, "EN-3SG", "3 人称単数現在の -s", "動詞", "初級",
            "t:verb+3sg+-aux",
            "",
            "主語が 3 人称単数（he / she / it / 単数の名詞）で現在の文では、動詞に -s / -es を付ける。",
            "英語で人称による動詞の変化が残っているのは、ほぼこの -s と be 動詞（am / is / are）だけ。",
            "古英語・中英語の南部では 3 人称単数現在の語尾は -eth（hath, doth, he loveth）だった。北部方言（古ノルド語との接触が多かった地域）で使われていた -es が、15〜17 世紀にかけて南へ広がり、標準語でも -s に置き換わった。1611 年の欽定訳聖書には -eth が残っており、古い文体の -eth はその名残である。",
            "日本語の動詞は人称で変化しないので、訳には現れない。逆に、-s があることで主語が単数だと分かり、主語が離れていても文の構造をつかむ手がかりになる。",
            "He plays the piano every day.", "彼は毎日ピアノを弾く。",
            Wp + "|English verbs|Third person singular present", Wp + "|English verbs|Archaic forms");

        yield return G(L, "EN-PAST", "過去形", "時制・相", "初級",
            "!l:have|be t:verb+past+-aux\n^ t:verb+past+-aux",
            "た|だ|ました|でした|かった",
            "動詞の過去形で、過去の一時点の出来事・状態を表す（今とは切り離して述べる）。",
            "規則動詞は -ed を付け、不規則動詞は went・saw・ate のように形が変わる。",
            "規則動詞の -ed は、ゲルマン語に特有の「歯音接尾辞」（t / d の音を付けて過去を作る仕組み）から来ている。この接尾辞は「do（する）」の過去形がくっついたものだという説もある。一方 sing → sang → sung のように母音を変える不規則動詞は、印欧祖語から受け継いだ「母音交替（アプラウト）」による古い仕組みで、強変化動詞と呼ばれる。歴史的には強変化動詞は次第に規則変化へ移っており（help の過去形は昔は holp だった）、不規則動詞は少しずつ減ってきた。went のように別の語（wend）の過去形を借りた補充形もある。",
            "日本語の「〜た」は過去だけでなく完了（もう食べた）も表すので、英語の過去形と現在完了の両方が「〜た」になりうる。逆に、英語の過去形を「〜していた」と訳した方が自然な場合（状態を表す動詞）もある。",
            "I walked to the station yesterday.", "昨日、駅まで歩いた。",
            Wp + "|Germanic weak verb|Origin of dental suffix", Wp + "|Germanic strong verb|Gradual disappearance");

        yield return G(L, "EN-IT-THAT", "形式主語 it（It is 〜 to / that …）", "文の種類", "中級",
            "^ w:it l:be *{1,3} w:to|that",
            "こと|のは|のが",
            "It is 〜 to … / It is 〜 that … で、長い主語（to 不定詞・that 節）を後ろに回し、主語の位置に it を置く。",
            "英語は頭でっかちな主語を嫌い、重い情報を文の後ろに置く傾向がある（文末重心）。この it は「それ」という意味を持たない形式的な主語。天候・時間の it（It is raining）も同じく意味の無い主語である。",
            "古英語は動詞の活用で主語の人称が分かったため、主語を言わない文（天候の文など）もあった。活用語尾が消えて主語を必ず置く言語になるにつれて、意味の無い it で主語の位置を埋める言い方が定着したと説明される。ドイツ語の es、フランス語の il にも同じ働きがある。",
            "「〜することは…だ」「…なのは〜だ」と、後ろの to 不定詞や that 節を主語にして訳す。it を「それ」と訳さない。",
            "It is important to sleep well.", "よく眠ることは大切だ。",
            Wp + "|Dummy pronoun|Extraposition", Wp + "|Dummy pronoun|Weather it");

        yield return G(L, "EN-NEGATION", "否定（not / never）", "文の種類", "初級",
            "w:not|n't|never",
            "ない|ません|ず|ぬ|なかった|決して",
            "not（短縮形 n't）や never で文を否定する。",
            "一般動詞の否定には do を補い（I don't know）、be 動詞・法助動詞はその後ろに not を置く（is not, can't）。",
            "not は古英語の nāwiht / nōwiht（「何も〜ない」、naught と同じ語）が縮まったもの。古英語では動詞の前の ne だけで否定したが、ne が弱くなると強調のため「ne … nāwiht（少しも）」と二重に言うようになり、最後には ne が消えて not だけが残った。否定の語が弱まって補強され、補強の語が新しい否定語になる、という繰り返しは「イェスペルセンの循環」と呼ばれ、フランス語の ne … pas → pas にも見られる。",
            "日本語では否定は文末の「〜ない」で表す。英語の not は動詞の近く（文の前の方）にあるので、訳では文末まで否定を持っていく必要がある。部分否定（not all＝すべてが〜とは限らない）に注意。",
            "I do not know his name.", "彼の名前は知らない。",
            Wp + "|Jespersen's cycle|English");

        yield return G(L, "EN-QUESTION", "疑問文（倒置・疑問詞）", "文の種類", "初級",
            "re:\\?\\s*$",
            "か|の？|かい|ですか|ますか|？|\\?",
            "助動詞・be 動詞を主語の前に出し（倒置）、文末に ? を付けて疑問文を作る。what / where などの疑問詞は文頭に置く。",
            "Yes / No で答える疑問文は語順を入れ替えて作り、情報を求める疑問文は疑問詞を文頭に出す。一般動詞の文では do を補う（Do you…?）。",
            "動詞を主語の前に出して疑問を表すのは、ゲルマン語に共通する語順の仕組み（ドイツ語 Kommst du?）を受け継いだもの。英語では一般動詞の倒置（Know you…?）は do を使う形に置き換わり、倒置は助動詞・be 動詞にだけ残った。",
            "日本語は語順を変えず、文末に「か」を付ける（または上がり調子で言う）だけで疑問文になる。疑問詞も文頭に出す必要はなく、尋ねたい位置にそのまま置く（「あなたは何を食べたの？」）。",
            "Where do you live?", "どこに住んでいますか。",
            Wp + "|English grammar|Questions", Wp + "|English verbs|Questions, negation, inversion and emphasis");

        yield return G(L, "EN-POSSESSIVE", "所有格の 's", "名詞", "初級",
            "!t:pron w:'s t:noun\n!t:pron w:'s t:adj t:noun",
            "の",
            "名詞に 's を付けて「〜の」と所有・所属を表す。",
            "主に人や生き物に使い、物には of を使うことが多い（the girl's bag / the legs of the table）。",
            "古英語の名詞の属格（所有を表す格）の語尾 -es（cyninges「王の」）の名残。格変化がほとんど消えた英語で、この語尾だけが「名詞句の後ろに付く印」として生き残った（the king of England's daughter のように句の最後に付く）。アポストロフィは、-es の e が落ちたことを示す印として書かれるようになったもので、「the king his crown の his が縮まったもの」という俗説も広まった。",
            "日本語の「〜の」に当たる。日本語の「の」は所有以外（「東京の大学」＝場所、「木の机」＝材料）にも広く使うので、逆に日本語から英語にするときは 's / of / 形容詞の使い分けが必要になる。",
            "This is my friend's car.", "これは友達の車です。",
            Wp + "|English possessive|History");

        yield return G(L, "EN-USED-TO", "used to（過去の習慣）", "時制・相", "中級",
            "w:used w:to t:verb",
            "ていた|ものだ|以前は|昔は|かつて",
            "used to + 動詞の原形で「（今は違うが）以前はよく〜したものだ」「以前は〜だった」。",
            "今はもうそうではない、という対比の含みがある。be used to 〜ing（〜に慣れている）とは別の表現なので注意。",
            "use はフランス語から借りた語（古フランス語 user「使う・慣れる」）で、古くは「習慣にしている」という意味でも使われた。その過去分詞・過去形 used が to 不定詞と結びつき、過去の習慣だけを表す決まった言い方として固定した（ウィクショナリーの語源: used ＋ to、use の古い意味「〜する習慣がある」）。現在形の I use to は使われなくなり、過去形だけが残った特殊な表現である。",
            "「以前は〜したものだ」「昔は〜だった」と、今との対比を訳に出す。",
            "I used to live in London.", "以前はロンドンに住んでいた。",
            Wt + "|used to|English");

        yield return G(L, "EN-IMPERATIVE", "命令文", "文の種類", "初級",
            "^ w:please? t:verb+base+-aux\n^ w:let w:'s|us\n^ w:do w:n't t:verb",
            "なさい|て|ください|しよう|ましょう|ないで",
            "主語を言わず、動詞の原形で文を始めて「〜しなさい」「〜して」と命令・依頼する。",
            "please を付けると依頼の調子になる。否定の命令は Don't 〜、勧誘は Let's 〜（〜しよう）。",
            "命令形は古英語では独自の活用形を持っていたが、語尾が消えて原形と同じ形になった。主語 you を言わないのは、聞き手が明らかなためで、多くの言語に共通する。Let's は let us（「私たちに〜させよ」）が縮まったもので、もとは命令文だったものが勧誘の決まり文句になった。",
            "日本語は相手との関係で「〜しなさい」「〜して」「〜してください」「〜しろ」を使い分けるので、場面に合わせて訳を選ぶ。英語の命令文は日本語の「〜しなさい」ほど強くないことが多い。",
            "Please open the window.", "窓を開けてください。",
            Wp + "|Imperative mood|English");
    }
}
