using LangStudio.Core.Models;
using LangStudio.Core.Text;

namespace LangStudio.Core.Analysis;

/// <summary>
/// 同梱の基本語（機能語と、よく使う語）。Web から辞書を取り込む前でも文法の検出ができるようにするためのもの。
/// 1 行 = 「語形|見出し語|タグ（解釈が複数なら ; 区切り）|日本語の意味」。
/// タグは文法パターンの t: と同じ（verb / noun / pron / prep / past / gen など）。
/// 辞書（t_form / t_lexeme）に同じ語があれば、そちらの解釈が先に来る。
/// </summary>
public static class CoreLexicon
{
    private static readonly Lazy<Dictionary<Lang, Dictionary<string, List<TokenAnalysis>>>> Data = new(Build);

    public static IReadOnlyList<TokenAnalysis> Lookup(Lang lang, string key) =>
        Data.Value[lang].TryGetValue(key, out var list) ? list : [];

    public static bool Contains(Lang lang, string key) => Data.Value[lang].ContainsKey(key);

    /// <summary>見出し語として載っているか（規則で推定した見出し語が実在するかの確認に使う）。</summary>
    public static bool IsLemma(Lang lang, string lemmaKey) =>
        Data.Value[lang].TryGetValue(lemmaKey, out var list) && list.Any(a => a.LemmaKey == lemmaKey);

    public static string? GlossOfLemma(Lang lang, string lemmaKey) =>
        Data.Value[lang].TryGetValue(lemmaKey, out var list) ? list.FirstOrDefault(a => a.LemmaKey == lemmaKey)?.GlossJa ?? list[0].GlossJa : null;

    public static IEnumerable<string> ChineseWords() => Data.Value[Lang.Zh].Keys;

    public static int Count(Lang lang) => Data.Value[lang].Count;

    /// <summary>英語の不規則動詞（原形・過去形・過去分詞・意味）。</summary>
    public static IReadOnlyList<(string Base, string Past, string Participle, string Gloss)> EnglishIrregularVerbs { get; } = ParseIrregulars();

    private static Dictionary<Lang, Dictionary<string, List<TokenAnalysis>>> Build()
    {
        var result = new Dictionary<Lang, Dictionary<string, List<TokenAnalysis>>>
        {
            [Lang.En] = Parse(Lang.En, English),
            [Lang.Ru] = Parse(Lang.Ru, Russian),
            [Lang.Zh] = Parse(Lang.Zh, Chinese),
        };

        // 不規則動詞の 3 つの形を英語に足す
        var en = result[Lang.En];
        foreach (var (baseForm, past, participle, gloss) in EnglishIrregularVerbs)
        {
            Add(en, baseForm, new TokenAnalysis(baseForm, baseForm, ["verb", "base"], AnalysisSource.Core, gloss));
            foreach (var form in past.Split('/'))
            {
                Add(en, form, new TokenAnalysis(baseForm, baseForm, form == participle ? ["verb", "past", "pp"] : ["verb", "past"], AnalysisSource.Core, gloss));
            }

            foreach (var form in participle.Split('/'))
            {
                if (!past.Split('/').Contains(form))
                {
                    Add(en, form, new TokenAnalysis(baseForm, baseForm, form == baseForm ? ["verb", "base", "pp"] : ["verb", "pp"], AnalysisSource.Core, gloss));
                }
            }
        }

        return result;
    }

    private static Dictionary<string, List<TokenAnalysis>> Parse(Lang lang, string data)
    {
        var map = new Dictionary<string, List<TokenAnalysis>>(StringComparer.Ordinal);
        foreach (var raw in data.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            var parts = line.Split('|');
            var surface = parts[0].Trim();
            var lemma = parts.Length > 1 && parts[1].Trim().Length > 0 ? parts[1].Trim() : surface;
            var tagSets = parts.Length > 2 ? parts[2].Split(';') : [""];
            var gloss = parts.Length > 3 ? parts[3].Trim() : null;
            foreach (var set in tagSets)
            {
                var tags = set.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                Add(map, TextKeys.Key(lang, surface), new TokenAnalysis(lemma, TextKeys.Key(lang, lemma), tags, AnalysisSource.Core, string.IsNullOrEmpty(gloss) ? null : gloss));
            }
        }

        return map;
    }

    private static void Add(Dictionary<string, List<TokenAnalysis>> map, string key, TokenAnalysis analysis)
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = [];
            map[key] = list;
        }

        if (!list.Any(a => a.LemmaKey == analysis.LemmaKey && a.Tags.SetEquals(analysis.Tags)))
        {
            list.Add(analysis);
        }
    }

    private static List<(string, string, string, string)> ParseIrregulars() =>
        IrregularVerbs.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)
            .Select(l => l.Split(' ', 4))
            .Select(p => (p[0], p[1], p[2], p.Length > 3 ? p[3] : ""))
            .ToList();

    private const string IrregularVerbs = """
        arise arose arisen 起こる
        awake awoke awoken 目覚める
        bear bore born/borne 産む・耐える
        beat beat beaten 打つ
        become became become 〜になる
        begin began begun 始める
        bend bent bent 曲げる
        bind bound bound 縛る
        bite bit bitten かむ
        blow blew blown 吹く
        break broke broken 壊す
        bring brought brought 持ってくる
        build built built 建てる
        buy bought bought 買う
        catch caught caught 捕まえる
        choose chose chosen 選ぶ
        come came come 来る
        cost cost cost （費用が）かかる
        cut cut cut 切る
        deal dealt dealt 扱う
        dig dug dug 掘る
        draw drew drawn 描く・引く
        drink drank drunk 飲む
        drive drove driven 運転する
        eat ate eaten 食べる
        fall fell fallen 落ちる
        feed fed fed 食べさせる
        feel felt felt 感じる
        fight fought fought 戦う
        find found found 見つける
        fly flew flown 飛ぶ
        forget forgot forgotten 忘れる
        forgive forgave forgiven 許す
        freeze froze frozen 凍る
        get got got/gotten 得る・〜になる
        give gave given 与える
        go went gone 行く
        grow grew grown 育つ
        hang hung hung 掛ける
        hear heard heard 聞く
        hide hid hidden 隠す
        hit hit hit 打つ
        hold held held 持つ・開催する
        hurt hurt hurt 傷つける
        keep kept kept 保つ
        know knew known 知っている
        lay laid laid 置く・横たえる
        lead led led 導く
        leave left left 去る・残す
        lend lent lent 貸す
        let let let 〜させる
        lie lay lain 横たわる
        light lit lit 灯す
        lose lost lost 失う
        make made made 作る
        mean meant meant 意味する
        meet met met 会う
        pay paid paid 払う
        put put put 置く
        quit quit quit やめる
        read read read 読む
        ride rode ridden 乗る
        ring rang rung 鳴る
        rise rose risen 上がる
        run ran run 走る
        say said said 言う
        see saw seen 見る
        seek sought sought 探す
        sell sold sold 売る
        send sent sent 送る
        set set set 置く・設定する
        shake shook shaken 振る
        shine shone shone 輝く
        shoot shot shot 撃つ
        show showed shown 見せる
        shut shut shut 閉める
        sing sang sung 歌う
        sink sank sunk 沈む
        sit sat sat 座る
        sleep slept slept 眠る
        speak spoke spoken 話す
        spend spent spent 過ごす・使う
        spread spread spread 広げる
        stand stood stood 立つ
        steal stole stolen 盗む
        stick stuck stuck くっつく
        strike struck struck 打つ
        swim swam swum 泳ぐ
        take took taken 取る
        teach taught taught 教える
        tear tore torn 裂く
        tell told told 伝える
        think thought thought 思う
        throw threw thrown 投げる
        understand understood understood 理解する
        wake woke woken 目覚める
        wear wore worn 着ている
        win won won 勝つ
        write wrote written 書く
        """;

    private const string English = """
        // 代名詞
        i|I|pron+1+s+nom|私
        me|I|pron+1+s+acc|私を・私に
        my|I|pron+det+1+s+poss|私の
        mine|I|pron+poss|私のもの
        you|you|pron+2|あなた
        your|you|pron+det+2+poss|あなたの
        he|he|pron+3+s+m+nom|彼
        him|he|pron+3+s+m+acc|彼を・彼に
        his|he|pron+det+3+s+m+poss|彼の
        she|she|pron+3+s+f+nom|彼女
        her|she|pron+det+3+s+f+acc+poss|彼女を・彼女の
        it|it|pron+3+s+n|それ
        its|it|pron+det+poss|その
        we|we|pron+1+p+nom|私たち
        us|we|pron+1+p+acc|私たちを
        our|we|pron+det+1+p+poss|私たちの
        they|they|pron+3+p+nom|彼ら
        them|they|pron+3+p+acc|彼らを
        their|they|pron+det+3+p+poss|彼らの
        this|this|det+pron+s|これ・この
        that|that|det+pron+conj+rel|あれ・あの・〜ということ
        these|this|det+pron+p|これら
        those|that|det+pron+p|あれら
        who|who|pron+wh+rel|誰・〜する人
        whom|who|pron+wh+rel+acc|誰を
        whose|who|pron+wh+rel+poss|誰の
        what|what|pron+wh|何
        which|which|pron+wh+rel+det|どれ・〜するもの
        where|where|adv+wh+rel|どこ
        when|when|adv+wh+conj|いつ・〜するとき
        why|why|adv+wh|なぜ
        how|how|adv+wh|どのように
        there|there|adv+expl|そこに
        // 冠詞・限定詞
        a|a|det+art|ひとつの
        an|a|det+art|ひとつの
        the|the|det+art|その
        some|some|det|いくらかの
        any|any|det|どんな・いくらかの
        every|every|det|すべての
        each|each|det|それぞれの
        no|no|det+neg|ひとつも〜ない
        all|all|det|すべての
        // be / have / do と法助動詞
        be|be|verb+aux+base|〜である・いる
        am|be|verb+aux+pres+1+s|〜である
        'm|be|verb+aux+pres+1+s|〜である
        is|be|verb+aux+pres+3sg|〜である
        are|be|verb+aux+pres|〜である
        're|be|verb+aux+pres|〜である
        was|be|verb+aux+past+s|〜であった
        were|be|verb+aux+past|〜であった
        been|be|verb+aux+pp|
        being|be|verb+aux+ing|
        's|be|verb+aux+pres+3sg+clitic|（is・has の短縮、または所有の 's）
        have|have|verb+aux+base|持つ
        has|have|verb+aux+3sg|持つ
        had|have|verb+aux+past+pp|持っていた
        've|have|verb+aux+pres|
        having|have|verb+aux+ing|
        do|do|verb+aux+base|する
        does|do|verb+aux+3sg|する
        did|do|verb+aux+past|した
        done|do|verb+pp|
        doing|do|verb+ing|
        will|will|aux+modal|〜だろう・〜するつもり
        'll|will|aux+modal|〜だろう
        would|will|aux+modal+past|〜だろう
        'd|will|aux+modal+past+clitic|
        shall|shall|aux+modal|〜しよう
        should|shall|aux+modal+past|〜すべき
        can|can|aux+modal|〜できる
        could|can|aux+modal+past|〜できた・〜かもしれない
        may|may|aux+modal|〜してもよい・〜かもしれない
        might|may|aux+modal+past|〜かもしれない
        must|must|aux+modal|〜しなければならない
        not|not|neg+adv|〜ない
        n't|not|neg+adv|〜ない
        never|never|neg+adv|決して〜ない
        // 前置詞・副詞の小辞
        in|in|prep+particle|〜の中で・〜に
        on|on|prep+particle|〜の上に
        at|at|prep|〜で
        to|to|prep+to|〜へ・〜に
        for|for|prep|〜のために
        of|of|prep|〜の
        with|with|prep|〜と一緒に・〜で
        from|from|prep|〜から
        by|by|prep+particle|〜によって・〜のそばに
        about|about|prep|〜について
        into|into|prep|〜の中へ
        over|over|prep+particle|〜の上を
        under|under|prep|〜の下に
        after|after|prep+conj|〜の後で
        before|before|prep+conj|〜の前に
        between|between|prep|〜の間に
        through|through|prep|〜を通って
        during|during|prep|〜の間
        without|without|prep|〜なしで
        since|since|prep+conj|〜以来
        until|until|prep+conj|〜まで
        against|against|prep|〜に反対して
        around|around|prep+particle|〜のまわりに
        near|near|prep|〜の近くに
        up|up|particle+adv|上へ
        down|down|particle+adv|下へ
        out|out|particle+adv|外へ
        off|off|particle+adv|離れて
        away|away|particle+adv|離れて
        back|back|particle+adv|戻って
        // 接続詞
        and|and|conj|そして
        or|or|conj|または
        but|but|conj|しかし
        if|if|conj|もし〜なら
        because|because|conj|〜なので
        so|so|conj+adv|だから・とても
        than|than|conj|〜よりも
        although|although|conj|〜だけれども
        though|though|conj|〜だけれども
        while|while|conj|〜する間に
        unless|unless|conj|〜しない限り
        whether|whether|conj|〜かどうか
        as|as|conj+prep|〜として・〜のように
        // よく使う副詞・形容詞
        very|very|adv|とても
        more|more|adv+cmp|もっと
        most|most|adv+sup|最も
        less|less|adv+cmp|より少なく
        better|good|adj+cmp|より良い
        best|good|adj+sup|最も良い
        worse|bad|adj+cmp|より悪い
        worst|bad|adj+sup|最も悪い
        please|please|adv|どうぞ
        let's|let|verb+imp|〜しよう
        already|already|adv|すでに
        yet|yet|adv|まだ
        often|often|adv|よく
        always|always|adv|いつも
        usually|usually|adv|ふだん
        also|also|adv|〜も
        too|too|adv|〜すぎる・〜も
        good|good|adj|良い
        bad|bad|adj|悪い
        big|big|adj|大きい
        small|small|adj|小さい
        old|old|adj|古い・年をとった
        new|new|adj|新しい
        tall|tall|adj|背が高い
        happy|happy|adj|幸せな
        fast|fast|adj+adv|速い
        early|early|adj+adv|早い
        hard|hard|adj+adv|難しい・熱心に
        easy|easy|adj|簡単な
        important|important|adj|重要な
        beautiful|beautiful|adj|美しい
        interesting|interesting|adj|面白い
        tired|tired|adj|疲れた
        // よく使う名詞・動詞
        walk|walk|verb+base;noun|歩く
        play|play|verb+base|遊ぶ
        study|study|verb+base;noun|勉強する
        work|work|verb+base;noun|働く・仕事
        live|live|verb+base|住む
        like|like|verb+base;prep|好む・〜のように
        want|want|verb+base|欲しい
        need|need|verb+base|必要とする
        open|open|verb+base;adj|開ける
        close|close|verb+base|閉める
        call|call|verb+base|呼ぶ・電話する
        help|help|verb+base|助ける
        use|use|verb+base|使う
        visit|visit|verb+base|訪れる
        finish|finish|verb+base|終える
        start|start|verb+base|始める
        look|look|verb+base|見る
        wait|wait|verb+base|待つ
        rain|rain|verb+base;noun|雨が降る・雨
        clean|clean|verb+base;adj|掃除する
        cook|cook|verb+base|料理する
        stay|stay|verb+base|滞在する
        give|give|verb+base|与える
        used|use|verb+past+pp|使った
        book|book|noun|本
        books|book|noun+pl|本
        letter|letter|noun|手紙
        house|house|noun|家
        school|school|noun|学校
        station|station|noun|駅
        room|room|noun|部屋
        car|car|noun|車
        city|city|noun|都市
        friend|friend|noun|友達
        friends|friend|noun+pl|友達
        people|person|noun+pl|人々
        man|man|noun|男
        woman|woman|noun|女
        child|child|noun|子ども
        children|child|noun+pl|子どもたち
        day|day|noun|日
        year|year|noun|年
        years|year|noun+pl|年
        time|time|noun|時間
        tomorrow|tomorrow|noun+adv|明日
        yesterday|yesterday|noun+adv|昨日
        today|today|noun+adv|今日
        english|English|noun+adj|英語
        japan|Japan|noun|日本
        japanese|Japanese|noun+adj|日本語・日本の
        tokyo|Tokyo|noun|東京
        london|London|noun|ロンドン
        window|window|noun|窓
        bridge|bridge|noun|橋
        cat|cat|noun|猫
        dog|dog|noun|犬
        story|story|noun|物語
        movie|movie|noun|映画
        """;

    private const string Russian = """
        // 人称代名詞
        я|я|pron+1+s+nom|私
        меня|я|pron+1+s+gen;pron+1+s+acc|私の・私を
        мне|я|pron+1+s+dat;pron+1+s+pre|私に
        мной|я|pron+1+s+ins|私と
        ты|ты|pron+2+s+nom|君
        тебя|ты|pron+2+s+gen;pron+2+s+acc|君を
        тебе|ты|pron+2+s+dat;pron+2+s+pre|君に
        тобой|ты|pron+2+s+ins|君と
        он|он|pron+3+s+m+nom|彼
        его|он|pron+3+s+m+gen;pron+3+s+m+acc;pron+poss|彼を・彼の
        него|он|pron+3+s+m+gen;pron+3+s+m+acc|彼
        ему|он|pron+3+s+m+dat|彼に
        нему|он|pron+3+s+m+dat|彼に
        им|он|pron+3+s+m+ins;pron+3+p+dat|彼と・彼らに
        ним|он|pron+3+s+m+ins;pron+3+p+dat|彼と・彼らに
        нём|он|pron+3+s+m+pre|彼について
        она|она|pron+3+s+f+nom|彼女
        её|она|pron+3+s+f+gen;pron+3+s+f+acc;pron+poss|彼女を・彼女の
        ее|она|pron+3+s+f+gen;pron+3+s+f+acc;pron+poss|彼女を・彼女の
        неё|она|pron+3+s+f+gen;pron+3+s+f+acc|彼女
        нее|она|pron+3+s+f+gen;pron+3+s+f+acc|彼女
        ей|она|pron+3+s+f+dat;pron+3+s+f+ins|彼女に
        ней|она|pron+3+s+f+dat;pron+3+s+f+ins;pron+3+s+f+pre|彼女
        оно|оно|pron+3+s+n+nom|それ
        мы|мы|pron+1+p+nom|私たち
        нас|мы|pron+1+p+gen;pron+1+p+acc;pron+1+p+pre|私たち
        нам|мы|pron+1+p+dat|私たちに
        нами|мы|pron+1+p+ins|私たちと
        вы|вы|pron+2+p+nom|あなた
        вас|вы|pron+2+p+gen;pron+2+p+acc;pron+2+p+pre|あなた
        вам|вы|pron+2+p+dat|あなたに
        вами|вы|pron+2+p+ins|あなたと
        они|они|pron+3+p+nom|彼ら
        их|они|pron+3+p+gen;pron+3+p+acc;pron+poss|彼らを・彼らの
        них|они|pron+3+p+gen;pron+3+p+acc;pron+3+p+pre|彼ら
        ими|они|pron+3+p+ins|彼らと
        ними|они|pron+3+p+ins|彼らと
        себя|себя|pron+refl+gen;pron+refl+acc|自分
        себе|себя|pron+refl+dat;pron+refl+pre|自分に
        // 所有代名詞・指示代名詞
        мой|мой|pron+poss+m+s+nom|私の
        моя|мой|pron+poss+f+s+nom|私の
        моё|мой|pron+poss+n+s+nom|私の
        мое|мой|pron+poss+n+s+nom|私の
        мои|мой|pron+poss+p+nom|私の
        мою|мой|pron+poss+f+s+acc|私の
        моего|мой|pron+poss+m+s+gen|私の
        твой|твой|pron+poss+m+s+nom|君の
        твоя|твой|pron+poss+f+s+nom|君の
        свой|свой|pron+poss+refl+m+s+nom|自分の
        свою|свой|pron+poss+refl+f+s+acc|自分の
        свои|свой|pron+poss+refl+p|自分の
        наш|наш|pron+poss+m+s+nom|私たちの
        наша|наш|pron+poss+f+s+nom|私たちの
        ваш|ваш|pron+poss+m+s+nom|あなたの
        этот|этот|det+m+s+nom|この
        эта|этот|det+f+s+nom|この
        это|это|pron+n+s+nom|これ
        эти|этот|det+p+nom|これらの
        тот|тот|det+m+s+nom|あの
        кто|кто|pron+wh+nom|誰
        что|что|pron+wh;conj|何・〜ということ
        где|где|adv+wh|どこで
        куда|куда|adv+wh|どこへ
        когда|когда|adv+wh;conj|いつ・〜するとき
        почему|почему|adv+wh|なぜ
        как|как|adv+wh;conj|どのように・〜のように
        какой|какой|pron+wh|どんな
        который|который|pron+rel+m+s+nom|〜するところの
        которая|который|pron+rel+f+s+nom|〜するところの
        которое|который|pron+rel+n+s+nom|〜するところの
        которые|который|pron+rel+p+nom|〜するところの
        которую|который|pron+rel+f+s+acc|〜するところの
        которого|который|pron+rel+m+s+gen;pron+rel+m+s+acc|〜するところの
        котором|который|pron+rel+m+s+pre|〜するところの
        // 前置詞（格の支配は RussianMorphology）
        в|в|prep|〜の中で・〜へ
        во|в|prep|〜の中で・〜へ
        на|на|prep|〜の上で・〜へ
        у|у|prep|〜のところに
        из|из|prep|〜から
        от|от|prep|〜から
        к|к|prep|〜の方へ
        ко|к|prep|〜の方へ
        с|с|prep|〜と一緒に・〜から
        со|с|prep|〜と一緒に・〜から
        о|о|prep|〜について
        об|о|prep|〜について
        обо|о|prep|〜について
        по|по|prep|〜に沿って・〜で
        за|за|prep|〜の向こうに・〜のために
        под|под|prep|〜の下に
        над|над|prep|〜の上に
        перед|перед|prep|〜の前に
        между|между|prep|〜の間に
        без|без|prep|〜なしで
        для|для|prep|〜のために
        до|до|prep|〜まで
        при|при|prep|〜のときに
        через|через|prep|〜を通って・〜後に
        про|про|prep|〜について
        около|около|prep|〜の近くに
        после|после|prep|〜の後で
        // 接続詞・小辞
        и|и|conj|そして
        а|а|conj|そして・一方
        но|но|conj|しかし
        или|или|conj|または
        чтобы|чтобы|conj|〜するために・〜するように
        если|если|conj|もし〜なら
        потому|потому|adv|それゆえ
        не|не|neg+particle|〜ない
        ни|ни|neg+particle|〜も〜ない
        нет|нет|neg+particle+pred|いいえ・〜がない
        да|да|particle|はい
        ли|ли|particle+q|〜かどうか
        бы|бы|particle+cond|（仮定・願望）
        же|же|particle|（強調）
        уже|уже|adv|もう
        ещё|ещё|adv|まだ・さらに
        еще|ещё|adv|まだ・さらに
        только|только|adv|〜だけ
        очень|очень|adv|とても
        тоже|тоже|adv|〜も
        здесь|здесь|adv|ここで
        там|там|adv|そこで
        сейчас|сейчас|adv|今
        сегодня|сегодня|adv|今日
        вчера|вчера|adv|昨日
        завтра|завтра|adv|明日
        часто|часто|adv|よく
        хорошо|хорошо|adv+pred|よく・よい
        // быть
        быть|быть|verb+inf+impf|〜である・ある
        был|быть|verb+aux+past+m+s+impf|〜だった・あった
        была|быть|verb+aux+past+f+s+impf|〜だった・あった
        было|быть|verb+aux+past+n+s+impf|〜だった・あった
        были|быть|verb+aux+past+p+impf|〜だった・あった
        буду|быть|verb+fut+1+s+aux|（未来）
        будешь|быть|verb+fut+2+s+aux|（未来）
        будет|быть|verb+fut+3+s+aux|（未来）
        будем|быть|verb+fut+1+p+aux|（未来）
        будете|быть|verb+fut+2+p+aux|（未来）
        будут|быть|verb+fut+3+p+aux|（未来）
        есть|быть|verb+pres+exist|ある・いる
        // 述語副詞・無人称
        можно|можно|pred+modal|〜してよい・〜できる
        нужно|нужно|pred+modal|〜する必要がある
        надо|надо|pred+modal|〜しなければならない
        нельзя|нельзя|pred+modal+neg|〜してはいけない
        холодно|холодно|pred+adv|寒い
        жарко|жарко|pred+adv|暑い
        интересно|интересно|pred+adv|面白い
        скучно|скучно|pred+adv|退屈だ
        трудно|трудно|pred+adv|難しい
        легко|легко|pred+adv|易しい
        нравится|нравиться|verb+pres+3+s+impf+refl|気に入っている
        нравятся|нравиться|verb+pres+3+p+impf+refl|気に入っている
        нравиться|нравиться|verb+inf+impf+refl|気に入る
        // 短語尾形容詞
        рад|рад|adj+short+m+s|うれしい
        рада|рад|adj+short+f+s|うれしい
        рады|рад|adj+short+p|うれしい
        должен|должен|adj+short+m+s+modal|〜しなければならない
        должна|должен|adj+short+f+s+modal|〜しなければならない
        должно|должен|adj+short+n+s+modal|〜しなければならない
        должны|должен|adj+short+p+modal|〜しなければならない
        готов|готов|adj+short+m+s|準備ができた
        готова|готов|adj+short+f+s|準備ができた
        прав|прав|adj+short+m+s|正しい
        права|прав|adj+short+f+s|正しい
        занят|занят|adj+short+m+s|忙しい
        занята|занят|adj+short+f+s|忙しい
        согласен|согласен|adj+short+m+s|同意している
        согласна|согласен|adj+short+f+s|同意している
        // 数詞
        один|один|num+m+s+nom|1
        одна|один|num+f+s+nom|1
        два|два|num+m+nom;num+m+acc|2
        две|два|num+f+nom;num+f+acc|2
        три|три|num+nom;num+acc|3
        четыре|четыре|num+nom;num+acc|4
        оба|оба|num+m+nom|両方
        обе|оба|num+f+nom|両方
        пять|пять|num+nom;num+acc|5
        шесть|шесть|num+nom;num+acc|6
        семь|семь|num+nom;num+acc|7
        восемь|восемь|num+nom;num+acc|8
        девять|девять|num+nom;num+acc|9
        десять|десять|num+nom;num+acc|10
        сколько|сколько|num+wh|いくつ
        много|много|num+adv|たくさん
        несколько|несколько|num|いくつかの
        // よく使う動詞（見出し語）
        читать|читать|verb+inf+impf|読む
        прочитать|прочитать|verb+inf+pf|読み終える
        писать|писать|verb+inf+impf|書く
        написать|написать|verb+inf+pf|書き上げる
        делать|делать|verb+inf+impf|する
        сделать|сделать|verb+inf+pf|し終える
        говорить|говорить|verb+inf+impf|話す
        сказать|сказать|verb+inf+pf|言う
        знать|знать|verb+inf+impf|知っている
        жить|жить|verb+inf+impf|住む
        работать|работать|verb+inf+impf|働く
        учиться|учиться|verb+inf+impf+refl|学ぶ
        изучать|изучать|verb+inf+impf|学ぶ
        любить|любить|verb+inf+impf|愛する
        хотеть|хотеть|verb+inf+impf|欲しい
        мочь|мочь|verb+inf+impf|できる
        идти|идти|verb+inf+impf+motion|（歩いて）行く［一方向］
        ходить|ходить|verb+inf+impf+motion|（歩いて）行く［往復・習慣］
        ехать|ехать|verb+inf+impf+motion|（乗り物で）行く［一方向］
        ездить|ездить|verb+inf+impf+motion|（乗り物で）行く［往復・習慣］
        лететь|лететь|verb+inf+impf+motion|飛んで行く［一方向］
        летать|летать|verb+inf+impf+motion|飛ぶ［往復・習慣］
        пойти|пойти|verb+inf+pf|出かける
        видеть|видеть|verb+inf+impf|見える
        смотреть|смотреть|verb+inf+impf|見る
        открыть|открыть|verb+inf+pf|開ける
        звонить|звонить|verb+inf+impf|電話する
        купить|купить|verb+inf+pf|買う
        пишу|писать|verb+pres+1+s+impf|書く
        живу|жить|verb+pres+1+s+impf|住む
        живёт|жить|verb+pres+3+s+impf|住む
        иду|идти|verb+pres+1+s+impf+motion|（歩いて）行く［一方向］
        хожу|ходить|verb+pres+1+s+impf+motion|（歩いて）行く［往復・習慣］
        хочу|хотеть|verb+pres+1+s+impf|欲しい
        могу|мочь|verb+pres+1+s+impf|できる
        видеть|видеть|verb+inf+impf|見える
        скажите|сказать|verb+imp+p+pf|言ってください
        придёт|прийти|verb+fut+3+s+pf|来る
        прийти|прийти|verb+inf+pf|来る
        помочь|помочь|verb+inf+pf|手伝う
        пожалуйста|пожалуйста|particle|どうぞ・〜してください
        ручка|ручка|noun+f+s+nom|ペン
        человек|человек|noun+m+s+nom|人
        лучше|хороший|adj+cmp;adv+cmp|より良い
        больше|большой|adj+cmp;adv+cmp|より大きい・もっと
        выше|высокий|adj+cmp;adv+cmp|より高い
        более|более|adv+cmp|より〜
        менее|менее|adv+cmp|より少なく
        чем|чем|conj|〜よりも
        // よく使う名詞・形容詞（見出し語）
        книга|книга|noun+f+s+nom|本
        дом|дом|noun+m+s+nom;noun+m+s+acc|家
        москва|Москва|noun+f+s+nom|モスクワ
        школа|школа|noun+f+s+nom|学校
        работа|работа|noun+f+s+nom|仕事
        брат|брат|noun+m+s+nom|兄弟
        сестра|сестра|noun+f+s+nom|姉妹
        друг|друг|noun+m+s+nom|友達
        стол|стол|noun+m+s+nom;noun+m+s+acc|机
        город|город|noun+m+s+nom;noun+m+s+acc|町
        университет|университет|noun+m+s+nom;noun+m+s+acc|大学
        письмо|письмо|noun+n+s+nom;noun+n+s+acc|手紙
        кофе|кофе|noun+m+s|コーヒー
        музыка|музыка|noun+f+s+nom|音楽
        машина|машина|noun+f+s+nom|車
        студент|студент|noun+m+s+nom|学生
        студентка|студентка|noun+f+s+nom|学生（女性）
        учитель|учитель|noun+m+s+nom|先生
        россия|Россия|noun+f+s+nom|ロシア
        япония|Япония|noun+f+s+nom|日本
        язык|язык|noun+m+s+nom;noun+m+s+acc|言語
        время|время|noun+n+s+nom;noun+n+s+acc|時間
        деньги|деньги|noun+p+nom;noun+p+acc|お金
        мама|мама|noun+f+s+nom|母
        папа|папа|noun+m+s+nom|父
        большой|большой|adj+m+s+nom|大きい
        новый|новый|adj+m+s+nom|新しい
        красивый|красивый|adj+m+s+nom|美しい
        интересный|интересный|adj+m+s+nom|面白い
        хороший|хороший|adj+m+s+nom|良い
        русский|русский|adj+m+s+nom|ロシアの
        японский|японский|adj+m+s+nom|日本の
        """;

    private const string Chinese = """
        // 助詞・介詞
        了|了|particle+aspect|〜した（完了）・〜になった（変化）
        着|着|particle+aspect|〜している（持続）
        过|过|particle+aspect;verb|〜したことがある（経験）・過ぎる
        的|的|particle+struct|〜の
        地|地|particle+struct;noun|〜に（副詞化）・土地
        得|得|particle+struct;verb|（様態・程度の補語を導く）・得る
        吗|吗|particle+q|〜か
        呢|呢|particle+q|〜は？・〜よ
        吧|吧|particle|〜でしょう・〜しよう
        啊|啊|particle|（感嘆）
        把|把|prep;cl|〜を（処置）
        被|被|prep+pass|〜に〜される
        比|比|prep|〜より
        在|在|prep;verb;adv+prog|〜で・〜にいる・〜している
        正在|正在|adv+prog|ちょうど〜している
        是|是|verb+copula|〜である
        有|有|verb|ある・いる・持っている
        没有|没有|verb+neg;adv+neg|ない・〜しなかった
        没|没|adv+neg;verb+neg|〜しなかった・ない
        不|不|adv+neg|〜ない
        会|会|modal;verb|〜できる・〜するだろう
        能|能|modal|〜できる
        可以|可以|modal|〜してよい・〜できる
        要|要|modal;verb|〜するつもり・必要だ
        想|想|modal;verb|〜したい・思う
        应该|应该|modal|〜すべき
        给|给|prep;verb|〜に・与える
        跟|跟|prep;conj|〜と
        和|和|conj;prep|〜と
        对|对|prep;adj|〜に対して・正しい
        从|从|prep|〜から
        到|到|prep;verb+result|〜まで・着く
        向|向|prep|〜に向かって
        往|往|prep|〜へ
        为了|为了|prep|〜のために
        因为|因为|conj|〜なので
        所以|所以|conj|だから
        虽然|虽然|conj|〜だけれども
        但是|但是|conj|しかし
        可是|可是|conj|しかし
        如果|如果|conj|もし〜なら
        就|就|adv|すぐに・それなら
        都|都|adv|みな
        也|也|adv|〜も
        还|还|adv|まだ・さらに
        很|很|adv|とても
        太|太|adv|〜すぎる
        最|最|adv|最も
        更|更|adv|さらに
        已经|已经|adv|すでに
        一起|一起|adv|一緒に
        // 数詞・量詞・代名詞
        一|一|num|1
        二|二|num|2
        两|两|num|2（量詞の前）
        三|三|num|3
        四|四|num|4
        五|五|num|5
        六|六|num|6
        七|七|num|7
        八|八|num|8
        九|九|num|9
        十|十|num|10
        百|百|num|100
        千|千|num|1000
        万|万|num|1万
        几|几|num+wh|いくつ
        这|这|pron+det|この・これ
        那|那|pron+det|あの・あれ
        每|每|det|毎〜
        个|个|cl|〜個
        本|本|cl|〜冊
        张|张|cl|〜枚
        只|只|cl;adv|〜匹・〜だけ
        条|条|cl|〜本（細長いもの）
        件|件|cl|〜着・〜件
        位|位|cl|〜名（敬意）
        杯|杯|cl;noun|〜杯
        辆|辆|cl|〜台
        次|次|cl|〜回
        双|双|cl|〜組
        块|块|cl|〜個・〜元
        岁|岁|cl|〜歳
        我|我|pron+1+s|私
        你|你|pron+2+s|あなた
        您|您|pron+2+s|あなた
        他|他|pron+3+s|彼
        她|她|pron+3+s|彼女
        它|它|pron+3+s|それ
        我们|我们|pron+1+p|私たち
        你们|你们|pron+2+p|あなたたち
        他们|他们|pron+3+p|彼ら
        她们|她们|pron+3+p|彼女たち
        什么|什么|pron+wh|何
        谁|谁|pron+wh|誰
        哪|哪|pron+wh|どれ
        哪里|哪里|pron+wh|どこ
        怎么|怎么|adv+wh|どのように・なぜ
        为什么|为什么|adv+wh|なぜ
        // 動詞
        去|去|verb+dir|行く
        来|来|verb+dir|来る
        看|看|verb|見る・読む
        吃|吃|verb|食べる
        喝|喝|verb|飲む
        买|买|verb|買う
        卖|卖|verb|売る
        学习|学习|verb;noun|学習する
        学|学|verb|学ぶ
        工作|工作|verb;noun|働く・仕事
        读|读|verb|読む
        写|写|verb|書く
        说|说|verb|話す・言う
        听|听|verb|聞く
        做|做|verb|する・作る
        知道|知道|verb|知っている
        喜欢|喜欢|verb|好きだ
        认识|认识|verb|知り合う
        住|住|verb|住む
        打开|打开|verb|開ける
        关|关|verb|閉める
        放|放|verb|置く
        拿|拿|verb|持つ
        送|送|verb|送る・贈る
        坐|坐|verb|座る・乗る
        走|走|verb|歩く・去る
        跑|跑|verb|走る
        睡觉|睡觉|verb|寝る
        回|回|verb+dir|帰る
        进|进|verb+dir|入る
        出|出|verb+dir|出る
        上|上|verb+dir;noun|上がる・上
        下|下|verb+dir;noun|下りる・下
        起来|起来|verb+dir|起きる・〜し始める
        完|完|verb+result|終わる
        懂|懂|verb+result|分かる
        见|见|verb+result|見る・会う
        开|开|verb|開ける・運転する
        偷|偷|verb|盗む
        下雨|下雨|verb|雨が降る
        洗|洗|verb|洗う
        找|找|verb|探す
        等|等|verb|待つ
        帮|帮|verb|助ける
        用|用|verb;prep|使う
        叫|叫|verb|呼ぶ・〜という名前だ
        告诉|告诉|verb|告げる
        觉得|觉得|verb|思う
        爱|爱|verb|愛する
        玩|玩|verb|遊ぶ
        唱|唱|verb|歌う
        休息|休息|verb|休む
        // 形容詞
        大|大|adj|大きい
        小|小|adj|小さい
        好|好|adj;verb+result|良い・ちゃんと〜し終える
        高|高|adj|高い
        快|快|adj|速い
        慢|慢|adj|遅い
        漂亮|漂亮|adj|きれい
        忙|忙|adj|忙しい
        累|累|adj|疲れた
        多|多|adj|多い
        少|少|adj|少ない
        新|新|adj|新しい
        难|难|adj|難しい
        容易|容易|adj|易しい
        干净|干净|adj|清潔だ
        清楚|清楚|adj|はっきりしている
        热|热|adj|暑い
        冷|冷|adj|寒い
        远|远|adj|遠い
        近|近|adj|近い
        // 名詞
        书|书|noun|本
        人|人|noun|人
        朋友|朋友|noun|友達
        老师|老师|noun|先生
        学生|学生|noun|学生
        中国|中国|noun|中国
        日本|日本|noun|日本
        汉语|汉语|noun|中国語
        中文|中文|noun|中国語
        日语|日语|noun|日本語
        公园|公园|noun|公園
        昨天|昨天|noun|昨日
        今天|今天|noun|今日
        明天|明天|noun|明日
        桌子|桌子|noun|机
        门|门|noun|ドア
        苹果|苹果|noun|りんご
        茶|茶|noun|お茶
        咖啡|咖啡|noun|コーヒー
        电影|电影|noun|映画
        东西|东西|noun|物
        钱|钱|noun|お金
        北京|北京|noun|北京
        时候|时候|noun|時
        小偷|小偷|noun|泥棒
        钱包|钱包|noun|財布
        雨|雨|noun|雨
        作业|作业|noun|宿題
        衣服|衣服|noun|服
        饭|饭|noun|ご飯
        字|字|noun|字
        车|车|noun|車
        房间|房间|noun|部屋
        学校|学校|noun|学校
        妈妈|妈妈|noun|母
        爸爸|爸爸|noun|父
        哥哥|哥哥|noun|兄
        弟弟|弟弟|noun|弟
        天气|天气|noun|天気
        问题|问题|noun|問題
        菜|菜|noun|料理
        水|水|noun|水
        歌|歌|noun|歌
        手机|手机|noun|携帯電話
        电脑|电脑|noun|パソコン
        上海|上海|noun|上海
        外面|外面|noun|外
        """;
}
