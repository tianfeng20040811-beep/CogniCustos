using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, night: fifty short things a student may say next, after sixteen kinds of answers ("the day after", "until 10pm", 「不是那个」, "can I move it", 「短一点」, "who is it with"). Many of them had no answer, opened a page of the
/// guide, or were taken for the name of an entry. What such words stand for depends only on what was told last, so they are put into the whole sentence here, and the rules for whole sentences do the rest.
/// </summary>
/// <remarks>
/// After an entry was only told of, a day or an hour with no verb is shown and not written ("if so, it would be on ..., it is not changed", with the button); after a change that was just written it changes the same thing once
/// more, and of a waiting card it changes the card.
/// </remarks>
public sealed partial class CogniCustosRuntime
{
    /// <summary>What the last answer listed for a deletion, and the turn; the turn that put a study plan under To confirm.</summary>
    private (string Said, int Turn)? _toDelete;

    private int _planMadeAt = -9;

    /// <summary>Where the thing would be, in the last answer that only showed it.</summary>
    private (string Title, DateTime Day, string Start, string End, bool Task, int Turn)? _wouldBeAt;

    /// <summary>The entry of which it was said that nobody is noted with it, and the turn: "with Ben" is the answer to that.</summary>
    private (string Name, int Turn)? _whoOf;

    /// <summary>The two parts of a course plan the last question named ("how much are the quiz and the midterm worth"), for "which one is worth more" and "when are they".</summary>
    private (string A, string B, int Turn)? _twoParts;

    /// <summary>The turn whose answer ended with "tell me the new time or day and I'll change it" (T236).</summary>
    private int _toWhatAt = -9;

    private void ForgetNextSaid() => (_toDelete, _planMadeAt, _toWhatAt, _wouldBeAt, _whoOf, _twoParts) = (null, -9, -9, null, null, null);

    private const string NxLeadEn = @"^\s*(?:(?:no+|nope|nah|sorry|oops|wait|actually|oh|ok(?:ay)?|k|but|please|pls|just|yes|yeah|yep|sure|alright|right|great|good|cool|well|hmm+|then|so|and|or|also|maybe|perhaps|hold\s+on|hang\s+on)[,.!\s]+)*",
        NxLeadZh = @"^(?:(?:不对|不是|错了|说错了|哦|噢|啊|嗯+|等等|等一下|抱歉|不好意思|好的?|行|那么?|要不|或者|对了|所以|然后)[，,。.！!\s]*)*",
        NxClockEn = @"(?:midnight|noon|(?:1[0-2]|0?[1-9])(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?|(?:1[3-9]|2[0-3])[:.][0-5]\d)",
        NxClockZh = @"(?:早上|上午|中午|下午|傍晚|晚上|半夜|夜里|凌晨)?\s*(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*点(?:半|一刻|三刻|钟)?|(?:半夜|午夜|零点)";

    private static readonly Regex
        NxNoEn = new(NxLeadEn + @"(?:no+|nope|nah|no\s+(?:thanks?|thank\s+you|need)|not\s+(?:that|this)(?:\s+one)?|not\s+(?:now|really)|don['’]?t(?:\s+(?:do\s+(?:it|that)|bother))?|never\s*mind|nvm|forget\s+(?:it|that|about\s+(?:it|that))|scrap\s+(?:it|that)|cancel(?:\s+(?:it|that|this))?|undo(?:\s+(?:it|that|this))?)(?:\s+(?:then|please|pls|now))*\s*[.!]*\s*$", Loose),
        NxNoZh = new(NxLeadZh + @"(?:算了[，,\s]*)?(?:不|不用|不要|不行|别|算了|没事|不是(?:那|这)(?:一)?(?:个|条|件)?|不要(?:那|这)(?:个|条)|取消(?:它|掉)?|撤销|撤回|当我没说)(?:了|吧|啦|的)*[。！!\s]*$", RegexOptions.CultureInvariant),
        NxNotThat = new(NxLeadEn + @"not\s+(?:that|this)(?:\s+(?:one|day|thing))?\s*[.!]*\s*$|" + NxLeadZh + @"(?:不是|不要)(?:那|这)(?:一)?(?:个|条|件|天)(?:啦|啊)?[。！!\s]*$", Loose),
        NxDeleteEn = new(NxLeadEn + @"(?:delete|remove|drop|erase)\s+(?:it|that|this)(?:\s+(?:one|then|please|pls|now|from\s+(?:my|the)\s+(?:calendar|tasks?)))*\s*[.!]*\s*$", Loose),
        NxDeleteZh = new(NxLeadZh + @"(?:把)?(?:它|这个|那个|这条|那条)?(?:删掉|删除|删了|删|去掉)(?:它|这个|那个|这条|那条)?(?:吧|了|啦)*[。！!\s]*$", RegexOptions.CultureInvariant),
        NxYesEn = new(@"^\s*(?:(?:oh|ok(?:ay)?|well|great|good|cool|yes|yeah)[,.\s]+)*(?:yes|yeah|yep|yup|sure|correct|right|exactly|please(?:\s+do)?|go\s+ahead|do\s+(?:it|that|so)|confirm(?:\s+it)?)(?:[,\s]+(?:please|pls|do\s+(?:it|that)|go\s+ahead|then|now|(?:delete|cancel|remove|add|move)\s+(?:it|that)))*\s*[.!]*\s*$", Loose),
        NxYesZh = new(@"^\s*(?:(?:好的?|行|嗯+|哦|对)[，,\s]*)*(?:是的?|对的?|没错|确认|确定|可以|要的?|改吧?|改了吧|删吧?|删了吧|就这样)(?:吧|啊|的|啦)*[。！!\s]*$", RegexOptions.CultureInvariant),
        NxElseEn = new(NxLeadEn + @"(?:(?:is\s+there\s+|do\s+i\s+have\s+)?(?:anything|something)\s+(?:else|more)(?:\s+(?:on|then|there|that\s+day))*|what\s+else(?:\s+(?:is\s+there|is\s+on|do\s+i\s+have))?|is\s+that\s+(?:all|it|everything)|that['’]?s\s+(?:all|it)(?=\s*\?))\s*\?*\s*$", Loose),
        NxElseZh = new(NxLeadZh + @"(?:(?:那天)?还有(?:没有)?(?:别的|其他的?|什么|啥|事情?|安排)?(?:事情?|安排)?(?:吗|么|呢)?|(?:还有吗|没别的了吗?|就这些(?:吗|了吗|(?=\s*[？?]))|没了吗?))[？?。\s]*$", RegexOptions.CultureInvariant),
        NxDayEn = new(NxLeadEn + @"(?:(?:on|to|for|make\s+it|(?:move|push|put|change)\s+it\s+(?:to\s+)?)\s*)*(?:(?<next>(?:the\s+)?(?:next\s+day|day\s+after(?:\s+that)?|following\s+day))|(?<prev>(?:the\s+)?(?:day\s+before(?:\s+that)?|previous\s+day))|(?<week>(?:the\s+)?same\s+(?:day|time|day\s+and\s+time|time\s+and\s+day)\s+(?:the\s+)?(?:next|following)\s+week|next\s+week,?\s+(?:the\s+)?same\s+(?:day|time)(?:\s+and\s+(?:the\s+)?(?:same\s+)?time)?|the\s+(?:week\s+after|following\s+week)(?:,?\s+(?:the\s+)?same\s+(?:day|time))?))(?:\s+(?:instead|then|please|pls|(?:at\s+the\s+)?same\s+time))*\s*[.!]*\s*$", Loose),
        NxDayZh = new(NxLeadZh + @"(?:还是|就|改|放|挪|推|换|约)?(?:到|成|在)?(?:(?<next>第二天|后一天|隔天|下一天|往后一天)|(?<prev>前一天|头一天|往前一天)|(?<week>下下?个?(?:周|星期|礼拜)(?:的)?(?:同一(?:天|时间|个时间)|同样的?(?:时间|日子|一天)|一样的?(?:时间|日子)|这个时间)|(?:下|后)一(?:周|个星期)(?:的)?同一天))(?:的?同一时间|时间不变)?(?:吧|好了|就行|就好)*[。！!\s]*$", RegexOptions.CultureInvariant),
        NxUntilEn = new(NxLeadEn + @"(?:(?:make|have|let)\s+it\s+(?:go|last|end|run)?\s*|it\s+(?:ends?|goes|lasts?|runs?)\s+|(?:go(?:es)?|lasts?|runs?)\s+)?(?:until|till|til|ending\s+(?:at|by)|ends?\s+(?:at|by)|finish(?:es|ing)?\s+(?:at|by))\s+(?<e>" + NxClockEn + @")(?:\s+(?:instead|please|pls|then))*\s*[.!]*\s*$", Loose),
        NxUntilZh = new(NxLeadZh + @"(?:一直|就|开|弄|玩|吃|学|打|持续|大概|差不多|应该)*(?:到|至)\s*(?<e>" + NxClockZh + @")(?:结束|为止|左右|吧|好了)*[。！!\s]*$", RegexOptions.CultureInvariant),
        NxEndEn = new(NxLeadEn + @"(?:extend|stretch|keep|end|finish|stop|cut|shorten|make)\s+(?:(?<x>it|that|this|(?:the|my|our)\s+[^,.?!\n]{2,40}?)\s+)(?:(?:end|finish|last|go|run)\s+)?(?:until|till|til|to|at|by)\s+(?<e>" + NxClockEn + @")(?:\s+(?:instead|please|pls|then))*\s*[.!]*\s*$", Loose),
        NxEndZh = new(NxLeadZh + @"(?:把)?(?:它|这个|那个)?(?:延长|延|拖|开|加长|缩短)(?:到|至)\s*(?<e>" + NxClockZh + @")(?:结束|为止|吧|好了)*[。！!\s]*$|" + NxLeadZh + @"(?:它|这个|那个)?(?<e>" + NxClockZh + @")(?:就)?(?:结束|散会|下课)(?:吧|好了)*[。！!\s]*$", RegexOptions.CultureInvariant),
        NxMayIEn = new(NxLeadEn + @"(?:(?:can|could|may|should)\s+(?:i|we|you)\s+(?:still\s+|maybe\s+|please\s+)?(?:move|change|reschedule|shift|push|postpone)\s+(?:it|that|this)|(?:can|could)\s+(?:it|that|this)\s+be\s+(?:moved|changed|rescheduled|shifted|postponed)|is\s+it\s+(?:possible|ok(?:ay)?)\s+(?:to|if\s+i)\s+(?:move|change|reschedule)\s+(?:it|that)|(?:i\s+(?:want|need|have|would\s+like)\s+to|i['’]?d\s+like\s+to|let['’]?s)\s+(?:move|change|reschedule|shift|push|postpone)\s+(?:it|that|this))\s*[?.!]*\s*$", Loose),
        NxMayIZh = new(NxLeadZh + @"(?:这个|那个|它|这条|那条|时间|日子|还|我|[，,\s])*(?:(?:能不能|可不可以|可以|能)(?:改|换|挪|调|移|变)(?:一?下|个|掉)?(?:时间|日子|天|期)?(?:吗|么|呢)?|(?:想|要|得|需要)(?:把它)?(?:改|换|挪|调)(?:一?下|个)?(?:时间|日子|期)?)(?:吧)?[？?。！!\s]*$", RegexOptions.CultureInvariant),
        NxLongerEn = new(NxLeadEn + @"(?:(?:(?:can|could|should|shall)\s+(?:we|i|you)\s+|i\s+(?:want|need)\s+(?:to\s+)?|let['’]?s\s+)?(?:make|keep|have)\s+(?:it|that|this)\s+(?:a\s+(?:bit|little)\s+|much\s+)?(?<w>shorter|longer)|(?:a\s+(?:bit|little)\s+)?(?<w>shorter|longer))(?:\s+(?:please|pls|then|if\s+possible))*\s*[?.!]*\s*$", Loose),
        NxLongerZh = new(NxLeadZh + @"(?:把它|它|这个|那个|再|能不能|可不可以|可以|能|想|要|时间)*(?:改|弄|开|变)?(?:得|的)?(?:再)?(?<w>短|长|久)(?:一?点|一些|些)儿?(?:吗|么|吧|行吗|可以吗|好吗)?[？?。！!\s]*$", RegexOptions.CultureInvariant),
        NxHalf = new(NxLeadEn + @"(?:(?:in|during|to|for)\s+)?(?:the\s+)?(?<h>morning|afternoon|evening)(?:\s+(?:instead|please|then|maybe|i\s+think))*\s*[.!]*\s*$|" + NxLeadZh + @"(?:改到?|放在?|挪到|还是|就)?(?<h>早上|上午|中午|下午|傍晚|晚上)(?:吧|好了|就行)*[。！!\s]*$", Loose),
        NxMeantEn = new(@"^\s*(?:(?:no+|nope|nah|sorry|oops|wait|actually|oh|i\s+mean(?:t)?|i\s+said|not\s+that(?:\s+(?:one|day))?|it['’]?s|on)[,.!\s]+)+(?<d>[^,.?!\n]{3,24}?)\s*[.!]*\s*$", Loose),
        NxMeantZh = new(@"^(?:(?:不对|不是|错了|说错了|抱歉|不好意思|我(?:是说|说的是|的意思是)|应该是|是|哦|啊|不)[，,。\s]*)+(?<d>[^，,。？?！!\n]{2,10}?)(?:啦|啊|吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        NxAboutEn = new(NxLeadEn + @"(?:(?:what|how)\s+about|what\s+if\s+(?:it\s+(?:is|was|were)|we\s+(?:do|did|make|made)\s+it)|or|maybe|make\s+it|is|would)\s+(?:on\s+|at\s+)?(?<v>[^,.?!\n]{1,30}?)(?:\s+(?:be\s+)?(?:ok(?:ay)?|fine|better|instead|then|possible))*\s*\?*\s*$", Loose),
        NxAboutZh = new(@"^(?:那么?|要不|或者|如果|要是|改到|放到|[，,\s])*(?<v>[^，,。？?！!\n]{2,14}?)(?:呢|行吗|可以吗|好吗|怎么样|行不行|可不可以)[？?。\s]*$", RegexOptions.CultureInvariant),
        NxSureEn = new(NxLeadEn + @"(?:(?:can|could)\s+you\s+)?(?:please\s+)?(?:check|look|try|see)(?:\s+(?:it|that|this))?\s+(?:again|once\s+more|one\s+more\s+time)\s*[?.!]*\s*$|" + NxLeadEn + @"(?:are\s+you\s+(?:really\s+)?sure(?:\s+(?:about\s+(?:that|it)|of\s+(?:that|it)))?|(?:really|for\s+real)|is\s+(?:that|it)\s+(?:right|correct|true)|double[\s-]?check(?:\s+(?:it|that))?)\s*[?.!]*\s*$", Loose),
        NxSureZh = new(NxLeadZh + @"(?:(?:你)?(?:帮我|再|麻烦)*(?:再)(?:查|看|核对|确认|检查)(?:一?下|一遍|一次|看)?|(?:你)?(?:真的|确定)(?:吗|么|不)?|(?:真|没)(?:错)?(?:的)?吗|对吗|没搞错吧)[？?。！!\s]*$", RegexOptions.CultureInvariant),
        NxDone = new(NxLeadEn + @"(?:(?:it|that)(?:['’]?s|\s+is|\s+has\s+been)\s+(?:(?:all|already|now|been)\s+)*(?:done|finished|completed?|submitted|handed\s+in)|(?:already\s+)?(?:done|finished)(?:\s+(?:it|that|already))?|i(?:['’]?ve|\s+have)?\s+(?:already\s+|just\s+)?(?:did|done|finished|submitted|handed\s+in)(?:\s+(?:it|that))(?:\s+(?:already|in))?)\s*[.!]*\s*$", Loose),
        NxLateEn = new(NxLeadEn + @"(?:is\s+it\s+(?:already\s+)?too\s+late|am\s+i\s+(?:too\s+)?late|(?:do\s+i|is\s+there)\s+still\s+(?:have\s+)?(?:enough\s+)?time|will\s+i\s+make\s+it|can\s+i\s+(?:still\s+)?(?:make|do)\s+it(?:\s+(?:in\s+time|on\s+time))?|(?:is\s+(?:there|that)\s+)?enough\s+time)\s*\?*\s*$", Loose),
        NxLateZh = new(NxLeadZh + @"(?:我|现在|还|是不是|会不会|[，,\s])*(?:(?:来不来得及|赶不赶得[上及]|时间(?:还)?够不够)(?:呢|啊)?[？?。\s]*$|(?:来得及|赶得上|赶得及|(?:太)?晚了|(?:还)?有时间|时间(?:还)?够)(?:(?:吗|么|吧|没有|不)[？?。\s]*$|\s*[？?]+\s*$))", RegexOptions.CultureInvariant),
        NxWhatTime = new(NxLeadEn + @"(?:(?:at\s+)?what\s+(?:time|day|date)(?:\s+(?:is\s+(?:it|that)|was\s+(?:it|that)))?|when(?:\s+(?:is|was)\s+(?:it|that))?)(?:\s+(?:then|again|now))+\s*\?*\s*$|^(?:那么?|所以|现在|[，,\s])+(?:是|改到|变成)?(?:几点|哪天|什么时候)(?:了|呢|啊)?[？?。\s]*$", Loose),
        NxNotSure = new(NxLeadEn + @"(?:(?:i\s+)?(?:am\s+|['’]m\s+)?not\s+sure(?:\s+(?:yet|when))?|(?:i\s+)?(?:don['’]?t|do\s+not)\s+know(?:\s+(?:yet|when))?|idk(?:\s+yet)?|(?:not\s+decided|undecided|no\s+idea)(?:\s+yet)?|(?:i(?:['’]ll|\s+will)\s+)?(?:let\s+you\s+know|think\s+about\s+it|see|decide\s+later)(?:\s+later)?|later|tbd)\s*[.!]*\s*$|" + NxLeadZh + @"(?:(?:我)?(?:也|还|现在)?(?:不知道|没想好|不确定|没有?定|没决定|不清楚)(?:呢|了|什么时候|几点|哪天)?|(?:到时候|以后|回头|晚点|待会|等会)(?:再说|再看|再定|告诉你)?|再说|再看看|再想想|我想想)(?:吧|了|啦)*[。！!\s]*$", Loose),
        NxCountEn = new(NxLeadEn + @"how\s+many(?:\s+(?:is|are|was|were)\s+(?:that|there|those|they|it))?(?:\s+(?:in\s+total|altogether|in\s+all|things|entries|of\s+them))*\s*\?*\s*$", Loose),
        NxCountZh = new(NxLeadZh + @"(?:一共|总共|加起来|这些|那些)*(?:有|是)?(?:几|多少)(?:个|件|条|场|项)?(?:事情?|安排|日程|任务)?(?:啊|呢|呀)?[？?。\s]*$", RegexOptions.CultureInvariant),
        NxWhereLong = new(NxLeadEn + @"(?:(?<w>where(?:['’]?s|\s+is)?\s+(?:it|that)(?:\s+(?:at|again))?|where)|(?<l>how\s+long(?:\s+(?:is\s+(?:it|that)|does\s+it\s+(?:take|last)|will\s+it\s+(?:take|last|be)))?))\s*\?*\s*$|" + NxLeadZh + @"(?:它|这个|那个)?(?:(?<w>(?:是)?在哪(?:里|儿)?|什么地方)|(?<l>(?:一共)?(?:要|开|是)?(?:多久|多长时间)))(?:啊|呢|来着)?[？?。\s]*$", Loose);

    private static readonly Regex
        NxMoreOfEn = new(NxLeadEn + @"which\s+(?:one\s+|of\s+(?:them|those|the\s+two)\s+)?(?:is\s+|counts?\s+(?:for\s+)?|weighs\s+|matters\s+|carries\s+)?(?:worth\s+)?(?:the\s+)?(?<w>more|most|bigger|biggest|heavier|heaviest|higher|highest|more\s+important|less|smaller|lower|least|lightest)(?:\s+(?:marks?|weight|important))?\s*\?*\s*$", Loose),
        NxMoreOfZh = new(NxLeadZh + @"(?:它们|这两个|两个里?)?(?:哪个|哪一个|谁)(?:占得?|的)?(?:分数?|比重|比例)?(?:占得?)?(?:更|比较|最)?(?<w>多|高|重|大|少|低)(?:一?些|一点)?[？?。\s]*$", RegexOptions.CultureInvariant),
        NxWhenBothEn = new(NxLeadEn + @"(?:when\s+(?:are|is)\s+(?:they|those|these|both(?:\s+of\s+them)?|each(?:\s+of\s+them)?)|(?:which|what)\s+weeks?(?:\s+(?:are|is)\s+(?:they|those|these|both|each))?(?:\s+in)?)\s*\?*\s*$", Loose),
        NxWhenBothZh = new(NxLeadZh + @"(?:它们|这两个|两个)?(?:分别|各|都)*(?:是|在)?(?:什么时候|第几周|哪一?周|哪天|几号)(?:考|交)?[？?。\s]*$", RegexOptions.CultureInvariant),
        NxShareBothEn = new(NxLeadEn + @"how\s+(?:much|many\s+marks)\s+(?:are|is|do|does)\s+(?:they|those|these|both(?:\s+of\s+them)?|each(?:\s+(?:one|of\s+them))?)(?:\s+(?:worth|count|carry|each))*\s*\?*\s*$", Loose),
        NxShareBothZh = new(NxLeadZh + @"(?:它们|这两个|两个)?(?:分别|各|都)*占(?:多少|几分|百分之几)(?:分)?[？?。\s]*$", RegexOptions.CultureInvariant),
        NxDiffer = new(@"\bdifferences?\s+between\s+(?:the\s+|a\s+)?(?<a>[^,?]{3,24}?)\s+and\s+(?:the\s+|a\s+)?(?<b>[^,?]{3,24}?)\s*\?*\s*$|^(?:那么?|请问|[，,\s])*(?<a>[^，,？?和跟与、]{2,9})(?:和|跟|与)(?<b>[^，,？?和跟与、]{2,9}?)(?:之间)?(?:有)?(?:什么|啥)(?:区别|不同|不一样)", Loose),
        // "when is the midterm and the assignment", 「期中和作业分别是第几周」
        NxTwoWhenEn = new(@"^(?:(?:and|so|ok(?:ay)?|hey|please)[,\s]+)*(?<q>when|(?:in\s+)?(?:which|what)\s+weeks?)\s+(?:is|are)\s+(?:the\s+|my\s+|our\s+)?(?<a>[^,?]{3,24}?)\s+and\s+(?:the\s+|my\s+|our\s+)?(?<b>[^,?]{3,24}?)(?:\s+(?:due|held|on))?\s*\?*\s*$", Loose),
        NxTwoWhenZh = new(@"^(?:那么?|请问|[，,\s])*(?<a>[^，,？?和跟与、]{2,9})(?:和|跟|与|还有|、)(?<b>[^，,？?和跟与、]{2,9}?)(?:分别|各|都)*(?:是|在)?(?<q>什么时候|第几周|哪一?周|哪一?天|几号)(?:考|交)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // whether a named thing can be moved, with no new time in it: "can I move the group meeting", 「小组会能改时间吗」, 「帮我把看牙医换个时间」
        NxMoveOfEn = new(NxLeadEn + @"(?:(?:can|could|may|should|would|shall)\s+(?:i|we|you)\s+(?:still\s+|maybe\s+|please\s+|help\s+me\s+)?(?:to\s+)?(?:move|reschedule|shift|postpone|push(?:\s+back)?|change|(?:change|move)\s+the\s+(?:time|date|day)\s+of|rearrange)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!\n]{3,40}?)|(?:can|could|may)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!\n]{3,40}?)\s+(?:still\s+|maybe\s+)?be\s+(?:moved|rescheduled|shifted|postponed|changed)|is\s+it\s+(?:possible|ok(?:ay)?)\s+(?:to|if\s+i)\s+(?:move|reschedule|shift|postpone|change)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!\n]{3,40}?))(?:\s+(?:to\s+(?:another|a\s+different|some\s+other)\s+(?:day|time|date)|please|pls))*\s*[?.!]*\s*$", Loose),
        NxMoveOfZh = new(@"^(?:那么?|请|麻烦你?|你?能不能|你?可不可以|你?可以|你?能|帮我|给我|我们?|想|要|需要|得|[，,\s])*(?:(?:把|将)(?<x>[^，,。？?！!\n]{2,16}?)(?:的)?(?:时间|日子|日期|截止日期?)?(?:改|换|挪|调|移)(?:一?个|一?下|掉)?(?:时间|日子|日期|天|期)?|(?:改|换|挪|调|调整|变)(?:一?下|一改)?(?<x>[^，,。？?！!\n把将个到成]{2,16}?)的(?:时间|日子|日期|截止日期?)|(?<x>[^，,。？?！!\n把将]{2,16}?)(?:的)?(?:时间|日子|日期|截止日期?)?(?:还)?(?:能不能|可不可以|可以|能|想|要|需要)(?:改|换|挪|调|移)(?:一?个|一?下)?(?:时间|日子|日期|天|期)?)(?:吗|么|吧|行吗|可以吗|好吗)*[？?。！!\s]*$", RegexOptions.CultureInvariant);

    /// <summary>Whole sentences that no rule read: a named thing that is to be moved with no new time said, and the weeks of two parts of a plan.</summary>
    private async Task<string> WholeSaidAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 90 || AsksToDelete(message)) return message;
        // "what is the difference between the quiz and the midterm": the model tells it, and "when are they" behind it is about the two
        if (NxDiffer.Match(message) is { Success: true } differ && PlanTable.IsKind(differ.Groups["a"].Value.Trim()) && PlanTable.IsKind(differ.Groups["b"].Value.Trim())) _twoParts = (differ.Groups["a"].Value.Trim(), differ.Groups["b"].Value.Trim(), _turnNo);
        if ((english ? NxTwoWhenEn : NxTwoWhenZh).Match(message) is { Success: true } two && (A: two.Groups["a"].Value.Trim(), B: two.Groups["b"].Value.Trim()) is var pair && PlanTable.IsKind(pair.A) && PlanTable.IsKind(pair.B)
            && ((await SaidThingAsync(pair.A, ct).ConfigureAwait(false)).Count == 0 || (await SaidThingAsync(pair.B, ct).ConfigureAwait(false)).Count == 0))
        {
            _twoParts = (pair.A, pair.B, _turnNo);
            return english ? $"when is the {pair.A} and when is the {pair.B}?" : $"{pair.A}是什么时候，{pair.B}是什么时候";
        }

        if ((english ? NxMoveOfEn : NxMoveOfZh).Match(message) is { Success: true } move && move.Groups["x"].Value.Trim() is { Length: > 1 } x && !NxItself.IsMatch(x) && !SaysDay(x) && !HourSaid.IsMatch(x) && await SaidThingAsync(x, ct).ConfigureAwait(false) is { Count: > 0 } those
            && those.Select(t => PlannerTools.SplitPlace(t.Title).Title.Trim()).Distinct(StringComparer.Ordinal).Count() == 1) return english ? $"i want to move the {x}" : $"我想改一下{Whole(x, those[0].Title)}的{(those[0].Task ? "截止日期" : "时间")}";
        // 「给实验三报告留两个小时」, "put 3 hours for it on saturday morning": time for the thing, and its name is not 「给实验三报告」
        if ((english ? NxKeepEn : NxKeepZh).Match(message) is { Success: true } keep && keep.Groups["x"].Value.Trim() is { Length: > 0 } for0)
        {
            var named = for0;
            if (NxItself.IsMatch(for0)) named = PlanSpoken() is { } part && _listedTurn < _turnNo - 1 ? (english ? "revise for the " : "复习") + part : await FocusAsync(2, ct).ConfigureAwait(false) is { } its ? TimeFor(its.Name, its.Task, english) : string.Empty;
            else if (!english && Regex.IsMatch(for0, "打电话|写信|发消息|买|送|洗|修|做饭|补课", RegexOptions.CultureInvariant)) named = "给" + for0;   // 「给妈妈打电话留半个小时」
            else if (!english && await SaidThingAsync(for0, ct).ConfigureAwait(false) is [var known]) named = TimeFor(PlannerTools.SplitPlace(known.Title).Title.Trim(), known.Task, false);
            if (named.Length > 1)
            {
                var (hours, on) = (keep.Groups["n"].Value.Trim(), (keep.Groups["w"].Value.Trim(' ', '，', ',') + " " + keep.Groups["z"].Value.Trim(' ', '，', ',')).Trim());
                if (SaysDay(on) || SaysWhen(on)) return english ? NxItself.IsMatch(for0) ? $"put {hours} for {(named.StartsWith("revise", StringComparison.Ordinal) ? string.Empty : "the ")}{named} {on}" : message : $"加个日程，{on.Replace(" ", string.Empty)}{named}{hours}";
            }
        }

        // "mark the library book as returned", "and the lab report as done", 「实验报告也写完了」: the task as the calendar calls it
        if ((english ? NxAsDoneEn : NxAsDoneZh).Match(message) is { Success: true } asDone && asDone.Groups["x"].Value.Trim() is { Length: > 1 } finished && !NxItself.IsMatch(finished) && await SaidThingAsync(finished, ct).ConfigureAwait(false) is [{ Task: true } doneTask]
            && PlannerTools.SplitPlace(doneTask.Title).Title.Trim() is var doneName && (english || message.Contains('也') || !message.Contains(doneName, StringComparison.Ordinal))) return english ? $"mark the {doneName} as done" : doneName + "做完了";
        // "how does January look?", "how's my Friday looking": what stands there
        if (english && NxMonthLook.Match(message) is { Success: true } month) return month.Groups["m"].Success ? $"what do I have in {month.Groups["m"].Value}?" : $"what do I have {(Regex.IsMatch(month.Groups["d"].Value, "day$", Loose) && !Regex.IsMatch(month.Groups["d"].Value, "^(?:today|next|this)", Loose) ? "on " : string.Empty)}{month.Groups["d"].Value}?";
        // "when am I done?" with no day talked of: today
        if ((english ? NxDoneWhenEn : NxDoneWhenZh).IsMatch(message) && !SaysDay(message) && TalkDay() is null && !(_listedTurn == _turnNo - 1 && _turnNo > 1)
            // 「几点走」, right after 「排练老师说加一个钟头」: when that one ends (12-27)
            && !(CanUnderstand && _lastAtOnce is { } justMoved && _turnNo - justMoved.Turn <= 1)) return english ? "when am I done today?" : "今天几点能忙完";
        // 「考完试以后有什么安排」
        if (!english && message.Contains("考完试", StringComparison.Ordinal) && AsksByForm(message)) return Regex.Replace(message, "考完试(?:以后|之后|后)?(?:我)?", "考试以后");
        // 「有一个任务做完了」, "one of my tasks is done": which one is asked
        if ((english ? NxOneDoneEn : NxOneDoneZh).IsMatch(message)) return english ? "mark a task as done" : "标成做完了";
        // "when is badminton", with none there: read as "my badminton", so that it is said that there is none
        if (english && NxWhenBare.Match(message) is { Success: true } bare && OtherTongue.IsActivity(bare.Groups["x"].Value) && (await SaidThingAsync(bare.Groups["x"].Value, ct).ConfigureAwait(false)).Count == 0) return $"when is my {bare.Groups["x"].Value.Trim()}?";
        // 「羽毛球呢」, "what about badminton" after the calendar was told: when it is
        if (_turnNo > 1 && (_listedTurn == _turnNo - 1 || _lastAtOnce?.Turn == _turnNo - 1 || _lastMade?.Turn == _turnNo - 1) && !(_wished is var (_, at) && _turnNo - at <= 2) && (english ? NxWhatOfEn : NxWhatOfZh).Match(message) is { Success: true } of && OtherTongue.IsActivity(of.Groups["x"].Value))
            return english ? $"when is my {of.Groups["x"].Value.Trim()}?" : of.Groups["x"].Value.Trim() + "什么时候";
        return message;
    }

    /// <summary>「碰头」 of 「要跟组员碰个头」: the name as it stands, when the words said are not in it.</summary>
    private static string Whole(string said, string title) => title.Contains(said, StringComparison.OrdinalIgnoreCase) ? said : PlannerTools.SplitPlace(title).Title.Trim();

    private const string NxLongZh = @"(?:(?:半|一|两|二|三|四|五|六|七|八|\d{1,2})\s*个?\s*半?\s*(?:小时|钟头)(?:半)?|(?:[一二三四五]?十|\d{1,3})\s*分钟|半个?小时)";

    private static readonly Regex
        NxAsDoneEn = new(NxLeadEn + @"(?:mark\s+|set\s+|put\s+)?(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,40}?)\s+as\s+(?:done|finished|completed?|returned|submitted|handed\s+in|turned\s+in|paid|sent|bought|read|cleaned)(?:\s+(?:too|as\s+well|please|pls|now))*\s*[.!]*\s*$", Loose),
        NxCoversEn = new(NxLeadEn + @"what\s*(?:(?:does|will|would)\s+(?:it|that|this)\s+(?:cover|include|test)|(?:['’]?s|\s+is)\s+(?:it|that|this)\s+(?:about|on|covering)|(?:['’]?s|\s+is)\s+(?:on|in)\s+(?:it|that)|(?:['’]?s|\s+is)\s+(?:covered|tested)(?:\s+in\s+it)?|(?:['’]?s|\s+is)\s+the\s+scope)\s*\?*\s*$|" + NxLeadEn + @"(?:which|what)\s+(?:chapters?|topics?|weeks?)(?:\s+(?:does\s+it\s+cover|is\s+it\s+on|are\s+(?:in\s+it|covered|tested)))?\s*\?*\s*$", Loose),
        NxCoversZh = new(NxLeadZh + @"(?:它|这场|这次|那场|会|要|都|主要)*(?:考|复习|包括)(?:些|的是)?(?:什么|啥|哪些|哪几[章周课节]|哪里|多少章)(?:内容|东西|章节)?(?:呢|啊)?[？?。\s]*$|" + NxLeadZh + @"(?:它|考试)?的?(?:范围|内容|考点)(?:是|有)?(?:什么|哪些|多少)?(?:呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        NxOfExamEn = new(@"^\s*(?:(?:and|so|ok(?:ay)?|oh)[,\s]+)*(?:is\s+(?:it|that|this)\s+(?:an?\s+)?(?:open|closed?)[\s-]*book(?:\s+exam)?|can\s+(?:i|we)\s+(?:bring|use|take)\s+(?:a\s+|my\s+)?[a-z ]{3,24}\s+(?:in|to|for|during)\s+(?:it|that|this))\s*\?*\s*$", Loose),
        NxOfExamZh = new(@"^(?:那么?|所以|[，,\s])*(?:它|这场|这次)?(?:占(?:总评|总分)?(?:多少|几)(?:分|%)?|(?:是)?(?:开卷|闭卷)(?:还是(?:开卷|闭卷))?(?:的)?(?:吗|么|考试吗)?|(?:能不能|可不可以|能|可以)带[\u4e00-\u9fffA-Za-z]{1,8}(?:吗|么)?)[？?。\s]*$", RegexOptions.CultureInvariant),
        NxLeadOnly = new(@"^(?:那么?|所以|它|这场|这次|[，,\s])+", RegexOptions.CultureInvariant),
        NxOneAlone = new(@"^(?:那么?|就|大概|嗯|[，,\s])*一点(?:钟|整)?(?:左右)?(?:吧|就行|就好|好了|可以)*[。！!\s]*$", RegexOptions.CultureInvariant),
        NxExamLongZh = new(NxLeadZh + @"(?:它|要|一共|会|大概)*(?:考|开|上)(?:多久|多长时间|几个小时|多少分钟)(?:呢|啊|来着)?[？?。\s]*$", RegexOptions.CultureInvariant),
        NxMonthLook = new(NxLeadEn + @"(?:how|what)(?:['’]?s|\s+is|\s+does|\s+will)\s+(?:my\s+|the\s+month\s+of\s+)?(?:(?<m>january|february|march|april|may|june|july|august|september|october|november|december|jan|feb|mar|apr|jun|jul|aug|sept?|oct|nov|dec)|(?<d>(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow|this\s+week(?:end)?|next\s+week(?:end)?|next\s+month))\s+(?:look(?:ing|s)?|going\s+to\s+be|shaping\s+up|be)(?:\s+like|\s+so\s+far|\s+for\s+me)*\s*\?*\s*$", Loose),
        NxAsDoneZh = new(@"^(?:还有|那|然后|对了|哦|[，,\s])*(?:我)?(?:把)?(?<x>[^，,。？?！!\n]{2,14}?)(?:我)?(?:也|都)?(?:已经)?(?:(?:写|做|弄|看|搞|改|读|画|复习|整理|准备)(?:完|好)|(?:交|还|买|寄|付|提交|搞定|完成)(?:完|掉|上去)?)(?:了|啦)+(?:哦|啦)?[。！!\s]*$", RegexOptions.CultureInvariant),
        NxLateWithEn = new(NxLeadEn + @"(?:i(?:['’]?m|\s+am|\s+will\s+be|['’]ll\s+be)\s+(?:running\s+|going\s+to\s+be\s+|so\s+|really\s+|a\s+bit\s+)*(?:late|behind)\s+(?:with|on|for)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,40}?)|i\s+(?:won['’]?t|can['’]?t|cannot|will\s+not|might\s+not|may\s+not)\s+(?:be\s+able\s+to\s+)?(?:finish|make|complete|submit|hand\s+in)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,40}?)\s+(?:in|on)\s+time|i\s+(?:need|want|could\s+(?:use|do\s+with))\s+(?:some\s+|a\s+(?:bit|little)\s+|a\s+lot\s+|much\s+)?(?:more\s+time|(?:(?:an?|one|two|three|four|five|a\s+few|\d{1,2})\s+(?:more|extra|additional)|another(?:\s+(?:two|three|four|few|\d{1,2}))?)\s+(?:days?|weeks?))\s+(?:for|on|with|to\s+(?:do|finish|write|complete))\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,40}?))\s*[.!]*\s*$", Loose),
        NxLateWithZh = new(@"^(?:完了|糟了|惨了|哎|唉|啊|[，,。！!\s])*(?:我(?:的)?)?(?<x>[^，,。？?！!\n我]{2,14}?)(?:我)?(?:可能|怕是|好像|估计|肯定|要)*(?:(?:来不及|赶不上|赶不完|赶不及|写不完|做不完|弄不完)(?:交|写|做|弄)?(?:了|啦)?|(?:能不能|可不可以|能|可以)?(?:多给|再给|多宽限|宽限|再宽限)(?:我)?(?:一?点儿?|几天|一两天|一?些)(?:时间)?(?:吗|么)?|的?时间(?:不够|不太够|不够用)(?:用)?(?:了)?|需要(?:更多|多一点儿?|多点)(?:的)?时间)[？?。！!\s]*$", RegexOptions.CultureInvariant),
        NxHalfDoneEn = new(NxLeadEn + @"(?:(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,40}?)\s+is\s+(?:only\s+|about\s+)?(?:half|almost|nearly|partly|mostly)\s+(?:done|finished|ready|written|complete)|i(?:['’]ve|\s+have)?\s+(?:only\s+|just\s+)?(?:started|begun|half\s+finished|(?:done|finished|written)\s+half\s+of)\s+(?:with\s+|on\s+)?(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,40}?))\s*[.!]*\s*$", Loose),
        NxHalfDoneZh = new(@"^(?:我(?:的)?)?(?<x>[^，,。？?！!\n我]{2,14}?)(?:我)?(?:才|只|刚|已经|都)*(?:写|做|弄|完成|准备)(?:了|到)?(?:一半|一点点?|一部分|个?开头|差不多|大半)(?:了|啦)?[。！!\s]*$|^(?:我)?(?:才|只|刚)?(?:开始)(?:写|做|弄|准备)(?<x>[^，,。？?！!\n]{2,14}?)(?:了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        NxDoneWhenEn = new(NxLeadEn + @"(?:when|what\s+time)\s+(?:am\s+i|do\s+i|will\s+i\s+be|can\s+i|does\s+(?:it|my\s+day|the\s+day))\s+(?:be\s+)?(?:done|free|finish(?:ed)?|off|end|start|go\s+home|leave)(?:\s+(?:then|that\s+day|again))*\s*\?*\s*$", Loose),
        NxDoneWhenZh = new(NxLeadZh + @"(?:那天|我|大概|到)*(?:几点|什么时候)(?:能|可以|会)?(?:忙完|结束|完事|回家|下课|下班|开始|有空|走|收工)(?:啊|呢|呀)?[？?。\s]*$", RegexOptions.CultureInvariant),
        NxAllRemindEn = new(NxLeadEn + @"(?:(?:can|could)\s+you\s+)?remind\s+me\s+(?:about|of)\s+(?:all(?:\s+of)?\s+(?:them|these|those)|them(?:\s+all)?|both(?:\s+of\s+them)?|each(?:\s+of\s+them|\s+one)?|everything|these|those|(?:all\s+(?:of\s+)?(?:my\s+|the\s+)?|every\s+)(?:tasks?|deadlines?|assignments?|entr(?:y|ies)|events?|meetings?|things?))\s*[.!?]*\s*$", Loose),
        NxAllRemindZh = new(NxLeadZh + @"(?:(?:把)?(?:它们|这些|那些)?(?:都|全部|全)(?:要)?提醒(?:一下)?我|(?:都|全部|每一?[个条件])(?:到时候?)?(?:给我)?提醒(?:我)?|提醒我(?:所有|全部|每一?[个条件])(?:的)?(?:作业|任务|日程|安排|事情?|截止日期?|考试)?|(?:所有|全部|每一?[个条件])(?:的)?(?:作业|任务|日程|安排|事情?)?(?:都|全)?(?:要|得|需要)?提醒(?:我)?)(?:吧|一下)?[。！!\s]*$", RegexOptions.CultureInvariant),
        NxKeepZh = new(@"^(?:那么?|好的?|就|请|帮我|给我|麻烦你?|[，,\s])*(?<w>[^，,。？?！!\n给为]{0,16}?)[，,\s]*(?:给|为)(?<x>[^，,。？?！!\n留]{1,16}?)(?:留|空|腾|安排|排|划|放)(?:出来?|个|下)?(?<n>" + NxLongZh + @")(?:的时间|来(?:做|写|弄))?(?:[，,\s]*(?<z>[^，,。？?！!\n]{2,16}?))?(?:吧|好了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        NxKeepEn = new(NxLeadEn + @"(?:(?:can|could)\s+you\s+)?(?:put|keep|block(?:\s+out)?|reserve|set\s+aside|save|give|leave|book|allocate|spend|add|schedule|plan)\s+(?:me\s+|in\s+)?(?<n>(?:an?|one|two|three|four|five|six|half\s+an|\d{1,2}(?:\.5)?)\s+(?:and\s+a\s+half\s+)?(?:hours?|hrs?|minutes?|mins?))\s+(?:for|on|to\s+(?:do|finish|write|work\s+on))\s+(?<x>it|that|this|(?:the|my|our)\s+[^,.?!\n]{2,40}?)\s+(?<w>)(?<z>(?:on|at|this|next|tomorrow|today|tonight|from|in\s+the|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b[^,.?!\n]{0,40}?)(?:\s+(?:please|pls|then))*\s*[.!]*\s*$", Loose),
        NxOneDoneEn = new(NxLeadEn + @"(?:i(?:['’]ve|\s+have)?\s+)?(?:just\s+|already\s+)?(?:(?:finished|completed|done(?:\s+with)?)\s+(?:a|one)(?:\s+of\s+(?:my|the))?\s+(?:tasks?|assignments?|things?)|(?:one|a)\s+(?:of\s+(?:my|the)\s+)?(?:tasks?|assignments?|things?)\s+(?:is|are)\s+(?:already\s+|now\s+)?(?:done|finished|completed?))\s*[.!]*\s*$", Loose),
        NxOneDoneZh = new(NxLeadZh + @"(?:我|有|刚|刚刚|已经|把|[，,\s])*(?:一|1)(?:个|项|件|份)(?:任务|作业|事情?|东西)(?:我)?(?:已经|刚刚?)?(?:做|写|弄|交|搞|办)?(?:完|好|掉)(?:成)?(?:了|啦)+[。！!\s]*$", RegexOptions.CultureInvariant);

    private static readonly Regex NxWhatOfEn = new(NxLeadEn + @"(?:(?:what|how)\s+about\s+)?(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,24}?)\s*\?*\s*$", Loose), NxWhatOfZh = new(@"^(?:那么?|还有|[，,\s])*(?<x>[^，,。？?！!\n]{2,8}?)呢[？?。\s]*$", RegexOptions.CultureInvariant),
        NxWhenBare = new(@"^\s*(?:(?:so|and|ok(?:ay)?|hey)[,\s]+)*(?:when|what\s+(?:time|day))(?:['’]?s|\s+is)\s+(?<x>(?!my\b|the\b|our\b)[^,.?!\n]{3,24}?)(?:\s+(?:again|on))?\s*\?*\s*$", Loose);

    // before anything else reads the sentence ----------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>A few words said right behind an answer, as the whole sentence they stand for; the same words when they stand for themselves.</summary>
    private async Task<string> NextSaidAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 90 || _turnNo < 2 || WorkNow.BringsText(message)) return message;
        var before = _turnNo - 1;
        var (no, delete, yes) = ((english ? NxNoEn : NxNoZh).IsMatch(message), (english ? NxDeleteEn : NxDeleteZh).IsMatch(message), (english ? NxYesEn : NxYesZh).IsMatch(message));

        // a study plan was put under To confirm
        if (_planMadeAt == before && PendingStudyPlan() is not null) return no || delete ? english ? "cancel the study plan" : "取消学习计划" : yes && !english ? "确认吧" : message;

        // what was named for a deletion was listed: a yes gets the same answer again, and a model never says that it was deleted
        if (_toDelete is var (listed, at) && at == before)
        {
            if (yes || delete || (english ? message.Trim().StartsWith("cancel", StringComparison.OrdinalIgnoreCase) : message.Contains("取消", StringComparison.Ordinal)) && no) return listed;
            if (no) return english ? "never mind" : "算了";
        }

        if (_twoParts is var (a, b, partsAt) && _turnNo - partsAt <= 2)
        {
            if ((english ? NxMoreOfEn : NxMoreOfZh).Match(message) is { Success: true } more) return english ? $"which is worth {(Regex.IsMatch(more.Groups["w"].Value, "less|smaller|lower|least|lightest", Loose) ? "less" : "more")}, the {a} or the {b}?" : $"{a}和{b}哪个占得{more.Groups["w"].Value}";
            if ((english ? NxWhenBothEn : NxWhenBothZh).IsMatch(message)) return english ? $"when is the {a} and when is the {b}?" : $"{a}是什么时候，{b}是什么时候";
            if ((english ? NxShareBothEn : NxShareBothZh).IsMatch(message)) return english ? $"how much are the {a} and the {b} worth?" : $"{a}和{b}各占多少";
        }

        // "are you sure?", 「再查一下」: the same question once more
        if ((english ? NxSureEn : NxSureZh).IsMatch(message) && _last is { Answer: null, Said: { Length: > 2 } asked } && !asked.Contains('\n') && AsksByForm(asked) && !ChangeAsked.IsMatch(asked)) return asked;

        // a move was only shown
        if (_heldBack is var (_, heldAt) && heldAt == before && _offeredTurn == before)
        {
            if (no || delete) return english ? "no" : "不用了";
            if (yes && !YesLikeThat.IsMatch(message)) return english ? "yes" : "可以";
            if (_wouldBeAt is not { } would || would.Turn != before) return message;
            var named = PlannerTools.SplitPlace(would.Title).Title.Trim();
            if ((english ? NxElseEn : NxElseZh).IsMatch(message)) return OnThat(would.Day, english);
            if ((english ? NxSureEn : NxSureZh).IsMatch(message) && _last.Said is { Length: > 2 } shown) return shown;
            if (!would.Task && NxHalf.Match(message) is { Success: true } inHalf) return english ? $"move the {named} to {DayText(would.Day, true)} in the {inHalf.Groups["h"].Value.ToLowerInvariant()}" : $"把{named}改到{DayText(would.Day, false)}{inHalf.Groups["h"].Value}";
            if (!would.Task && (english ? NxLongerEn : NxLongerZh).Match(message) is { Success: true } wide) return english ? $"make the {named} {wide.Groups["w"].Value.ToLowerInvariant()}" : $"{named}{wide.Groups["w"].Value}一点";
            if ((english ? NxMayIEn : NxMayIZh).IsMatch(message)) return english ? $"i want to move the {named}" : $"我想改一下{named}的{(would.Task ? "截止日期" : "时间")}";
            if ((english ? NxLateEn : NxLateZh).IsMatch(message)) return english ? $"how many days until the {named}?" : $"离{named}还有几天";
            if (!would.Task && !AsksByForm(message) && PlaceAlone(message) is { } thereAt) return english ? $"set the place of the {named} to {thereAt}" : $"{named}的地点是{thereAt}";
            if (AfterWhat(message, would.Day, Hour(would.Start), Hour(would.End), english, moved: true) is not { } then) return message;
            // 「那改到五点吧」, "yes but make it 5pm": decided, so it is done; "what about 5", 「五点」 is shown again
            if (!AsksByForm(message) && !message.Contains('?') && (NxVerb.IsMatch(message) || NxDecided.IsMatch(message))) return english ? $"move the {named} to {then}" : $"把{named}改到{then}";
            return english ? $"is it possible to move the {named} to {then}?" : $"{named}能改到{then}吗";
        }

        // "When should it move to?"
        var cardAt = Math.Max(_lastMade is var (_, putAt) ? putAt : -9, _lastRevised?.Turn ?? -9);
        if (_changeWhen is { } when && _changeWhenAt == before && _lastAtOnce?.Turn != before && cardAt != before && _nextWeekMove is null)
        {
            var name = BareTitle(when.Target);
            var (start, end) = (Hour(when.Target.Start), Hour(when.Target.End));
            if (yes) return english ? $"move the {name}" : $"把{name}改一下";
            if (delete) return english ? $"cancel the {name}" : $"取消{name}";
            if (no || NxNotSure.IsMatch(message)) return english ? "never mind" : "算了";
            if (NxWhatTime.IsMatch(message) || (english ? NxSureEn : NxSureZh).IsMatch(message)) return english ? $"when is the {name}?" : $"{name}什么时候";
            if (when.Target.Task is null && (english ? NxLongerEn : NxLongerZh).Match(message) is { Success: true } howWide) return english ? $"make the {name} {howWide.Groups["w"].Value.ToLowerInvariant()}" : $"{name}{howWide.Groups["w"].Value}一点";
            if ((english ? NxLateEn : NxLateZh).IsMatch(message)) return english ? $"how many days until the {name}?" : $"离{name}还有几天";
            if ((english ? NxElseEn : NxElseZh).IsMatch(message) && when.Target.Date != DateTime.MinValue) return OnThat(when.Target.Date, english);
            if ((english ? NxCalledEn : NxCalledZh).Match(message) is { Success: true } newName && !RnNoName.IsMatch(newName.Groups["n"].Value)) return english ? $"rename the {name} to {newName.Groups["n"].Value.Trim()}" : $"把{name}改名叫{newName.Groups["n"].Value.Trim()}";
            if (NxHalf.Match(message) is { Success: true } half && !NxInHalf(start, half.Groups["h"].Value)) return english ? $"move the {name} to the {half.Groups["h"].Value.ToLowerInvariant()}" : $"把{name}挪到{half.Groups["h"].Value}";
            if (!english && NxOneAlone.IsMatch(message)) return $"把{name}改到1点";
            if (NxWhereLong.Match(message) is { Success: true } what) return english ? what.Groups["w"].Success ? $"where is the {name}?" : $"how long is the {name}?" : what.Groups["w"].Success ? $"{name}在哪？" : $"{name}要多久？";
            if (PlaceAlone(message) is { } where && when.Target.Task is null) return english ? $"set the place of the {name} to {where}" : $"{name}的地点是{where}";
            if (LongAlone(message) is > 0 and < 24 * 60 and var minutes && when.Target.Task is null) return english ? $"make the {name} {minutes} minutes long" : $"把{name}改成{minutes}分钟";
            if (when.Target.Date != DateTime.MinValue && AfterWhat(message, when.Target.Date, start, end, english) is { } to) return english ? $"move the {name} to {to}" : $"把{name}改到{to}";
            return message;
        }

        // "what does it cover", 「考哪些」 after an exam of the calendar was told: that exam, not the first test of the plan
        if ((english ? NxCoversEn : NxCoversZh).IsMatch(message) && _listedTurn == before && _dayListed is [_] && await FocusAsync(1, ct).ConfigureAwait(false) is { Task: false, Card: null } exam && TitleExam.IsMatch(exam.Name)) return english ? $"what does the {exam.Name} cover?" : exam.Name + "考什么";
        // 「占多少分」, "is it open book", 「能带计算器吗」 of that exam: with its name the plan can be asked
        if (_listedTurn == before && _dayListed is [_] && ((english ? NxOfExamEn : NxOfExamZh).IsMatch(message)) && await FocusAsync(1, ct).ConfigureAwait(false) is { Task: false, Card: null } told0 && TitleExam.IsMatch(told0.Name))
            return english ? Regex.Replace(message.Trim(), @"\b(?:it|that|this)\b", $"the {told0.Name}", Loose) : told0.Name + NxLeadOnly.Replace(message.Trim(), string.Empty);
        // 「考多久」 of it
        if (!english && NxExamLongZh.IsMatch(message)) return "要多久";
        // "and when am I done?" after a day was told: of that day
        if ((english ? NxDoneWhenEn : NxDoneWhenZh).IsMatch(message) && TalkDay() is { } thatDay) return english ? $"when am I done on {DayText(thatDay, true)}?" : $"{DayText(thatDay, false)}几点能忙完";
        // "what's the earliest one?" after the tasks, with none of them told
        if (_tasksSpoken == before && !(_manyListed is var (_, _, manyAt) && manyAt == before) && (english ? WhichFirstEn : WhichFirstZh).IsMatch(message)) return english ? "what is the nearest deadline?" : "最近的截止是哪个";
        if (_dayListed is { Count: > 1 } && _listedTurn == before && !english && NxDone.IsMatch(message)) return message;
        if (_dayListed is { Count: > 1 } && _listedTurn == before && NxDone.IsMatch(message)) return "mark it as done";
        // "with Ben" after "tell me who it is": it belongs to the name
        if (_whoOf is var (entry, whoAt) && whoAt == before && WhoSaid(message, english) is { } with && WithThem(with, english, entry) is { } both) return english ? $"rename the {entry} to {both}" : $"把{entry}改名叫{both}";
        if (await FocusAsync(1, ct).ConfigureAwait(false) is not { } it) return message;
        var its = await WithItsDayAsync(it, english, ct).ConfigureAwait(false);
        var changed = _lastAtOnce?.Turn == before;
        var card = it.Card is not null && !changed;
        // one entry of a day that was asked about: "3pm" may be what they are free for
        var ofDay = !changed && !card && _dayBefore is var (_, dayAt) && dayAt == before;

        if (card && no && !message.Contains("算了", StringComparison.Ordinal) && !RefusesOnly(message) && !(_lastRevised?.Turn == before && NxUndo.IsMatch(message))) return english ? "cancel that" : "取消吧";
        if (changed && (delete || no))
        {
            if (delete) return english ? $"cancel the {its.Name}" : $"取消{its.Name}";
            return NxUndo.IsMatch(message) ? message : english ? "never mind" : "算了";
        }

        if ((card || changed) && (english ? NxElseEn : NxElseZh).IsMatch(message)) return OnThat(it.Day, english);
        if (changed && !AsksForOldTime(message) && !Regex.IsMatch(message, @"原|以前|之前|\b(?:old|original|before)\b", Loose) && (english ? TmSameTimeEn : TmSameTimeZh).IsMatch(message) && Regex.IsMatch(message, "time|时间|不变|照旧", Loose)) return english ? "when is it?" : "它什么时候？";
        if (it.Task && NxDone.IsMatch(message) && english) return "mark it as done";
        if ((card || changed) && (english ? NxSureEn : NxSureZh).IsMatch(message) || NxWhatTime.IsMatch(message)) return english ? "when is it?" : "它什么时候？";
        if ((english ? NxLateEn : NxLateZh).IsMatch(message) && !card && (english || !changed)) return english ? $"how many days until the {it.Name}?" : $"离{it.Name}还有几天";
        if (!card && (english ? NxMayIEn : NxMayIZh).IsMatch(message)) return english ? $"i want to move the {its.Name}" : it.Task ? $"我想改一下{its.Name}的截止日期" : $"{its.Name}想改个时间";
        if (!it.Task && (english ? NxLongerEn : NxLongerZh).Match(message) is { Success: true } longer) return english ? $"make the {its.Name} {longer.Groups["w"].Value.ToLowerInvariant()}" : $"{its.Name}{longer.Groups["w"].Value}一点";
        // "evening" of a thing that is at seven already: nothing to move (a second card of it was put down, 3B, 12-26)
        if (NxHalf.Match(message) is { Success: true } already && !ofDay && NxInHalf(it.Start, already.Groups["h"].Value)) return card ? english ? "yes" : "好的" : english ? "when is it?" : "它什么时候？";
        // 「小组会 7 点」, and then 「上午」: the hour was said, only the half of the day was not (12-29: 「改到上午几点」 was asked)
        if (NxHalf.Match(message) is { Success: true } halfOf && !ofDay && !it.Task && it.Start is { } now0 && HourWithoutHalf(_talkSoFar.Count > 0 ? _talkSoFar[^1].Said : string.Empty, now0) && now0.AddHours(12) is var turned && NxInHalf(turned, halfOf.Groups["h"].Value))
        {
            // the change it goes on from waits itself (「小组会」 of "ABC123 group discussion"): so does this one
            if (!changed && Gate.Pending().Any(p => p.Changes.Count > 0 && Field(p.Changes[0].Payload, "title") is { Length: > 1 } waits && BareName(waits).Equals(BareName(its.Name), StringComparison.OrdinalIgnoreCase))) _halfOfShown = _turnNo;
            return english ? $"move the {its.Name} to {turned.ToString(turned.Minute == 0 ? "h tt" : "h:mm tt", CultureInfo.InvariantCulture).ToLowerInvariant()}" : $"把{its.Name}改到{halfOf.Groups["h"].Value}{(turned.Hour + 11) % 12 + 1}点{(turned.Minute == 0 ? string.Empty : turned.Minute == 30 ? "半" : turned.Minute.ToString(CultureInfo.InvariantCulture) + "分")}";
        }

        if (NxHalf.Match(message) is { Success: true } part && !ofDay && it.Start is not null) return english ? $"move the {its.Name} to the {part.Groups["h"].Value.ToLowerInvariant()}" : $"把{its.Name}挪到{part.Groups["h"].Value}";
        if (!it.Task && !card && !changed && !ofDay && !AsksByForm(message) && !message.Contains('?') && PlaceAlone(message) is { } place) return english ? $"set the place of the {its.Name} to {place}" : $"{its.Name}的地点是{place}";
        // "extend it until 5pm": an order, so it is done
        if (it is { Task: false, Start: { } from } && (english ? NxEndEn : NxEndZh).Match(message) is { Success: true } stop && (!stop.Groups["x"].Success || Regex.IsMatch(stop.Groups["x"].Value, "^(?:it|that|this)$", Loose)) && EndAt(stop.Groups["e"].Value, from, english) is { } span)
            return card ? (english ? "make it " : "改到") + span : english ? $"move the {its.Name} to {DayText(it.Day, true)} {span}" : $"把{its.Name}改到{DayText(it.Day, false)}{span}";
        // "sorry i meant tuesday" after a question about a day: the same question of that day
        if (ofDay || _dayBefore is var (_, alsoAt) && alsoAt == before && !changed && !card)
            return (english ? NxMeantEn : NxMeantZh).Match(message) is { Success: true } meant && SaysDay(meant.Groups["d"].Value) && OnlyWhen(meant.Groups["d"].Value) ? english ? $"what about {meant.Groups["d"].Value.Trim()}?" : meant.Groups["d"].Value.Trim() + "呢" : message;
        if (it.Day == default) return message;

        if (card || changed)
        {
            // what stands there already knows "on Monday", "3pm" and "an hour later"; the day after its own and the end were missing
            var far = (english ? NxDayEn : NxDayZh).IsMatch(message) || !changed && (english ? NxUntilEn : NxUntilZh).IsMatch(message);
            if (!far || AfterWhat(message, it.Day, it.Start, it.End, english) is not { } new1) return message;
            return card ? (english ? "make it " : "改到") + new1 : english ? $"move the {its.Name} to {new1}" : $"把{its.Name}改到{new1}";
        }

        if (NxVerb.IsMatch(message))
        {
            // 「改到第二天」, "make it the same day next week": an order, so it is done
            return ((english ? NxDayEn : NxDayZh).IsMatch(message) || (english ? NxUntilEn : NxUntilZh).IsMatch(message)) && AfterWhat(message, it.Day, it.Start, it.End, english) is { } there ? english ? $"move the {its.Name} to {there}" : $"把{its.Name}改到{there}" : message;
        }

        // "Tell me the new time or day and I'll change it": so a day or an hour alone is the order
        if (_toWhatAt == before && !AsksByForm(message) && AfterWhat(message.Trim().TrimEnd('吧'), it.Day, it.Start, it.End, english, bare: true) is { } said0) return english ? $"move the {its.Name} to {said0}" : $"把{its.Name}改到{said0}";
        // 「那就四点一刻」, with a change of it that waits: the card is changed, and nothing is asked whether it could be (12-27)
        if (ChangeWaitsFor(its.Name)) return message;
        // 「七点」, "sunday", after the line of a thing was told: the trained reader hears whether it is moved there or only asked
        if ((ReadsBeside ?? TrainedReader) && !AsksByForm(message) && !message.Contains('?') && !message.Contains('？')) return message;
        // told only: it is shown how it would be, and nothing is written
        if (_otherTime is not null || _wished is var (_, wishedAt) && _turnNo - wishedAt <= 3 || _longAsked is var (_, longAt) && _turnNo - longAt <= 2 || _changeAsk is { } unanswered && _turnNo - unanswered.Turn <= 1 || _nextWeekMove is not null || AsksByForm(message) && !message.Contains('?')) return message;
        var said = (english ? NxMeantEn : NxMeantZh).Match(message) is { Success: true } other && SaysDay(other.Groups["d"].Value) && OnlyWhen(other.Groups["d"].Value) ? other.Groups["d"].Value.Trim() : message.Trim().TrimEnd('?', '？');
        if (ShiftSaid(said) is not null && !(english ? NxDayEn : NxDayZh).IsMatch(said) || AfterWhat(said, it.Day, it.Start, it.End, english, bare: true) is not { } would1) return message;
        return would1 == Now(it) ? english ? "when is it?" : "它什么时候？" : english ? $"is it possible to move the {its.Name} to {would1}?" : $"{its.Name}能改到{would1}吗";

        string OnThat(DateTime day, bool en) => en ? $"what do I have on {DayText(day, true)}?" : DayText(day, false) + "有什么安排";
        string Now(FocusThing thing) => thing.Start is { } s ? Plainly(s, english) : string.Empty;
        static TimeOnly? Hour(string s) => TimeOnly.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
    }

    private static readonly Regex NxAlone = new(@"^\s*(?:(?:it['’]?s|with|just|only)\s+)*(?:nobody|no\s+one(?:\s+else)?|none|no|nope|no\s+thanks|just\s+me|only\s+me|me|myself|alone|by\s+myself)\s*[.!]*\s*$|^(?:是|就|只有|只|[，,\s])*(?:没有?谁|没有?人|没别人|没有别人|(?:就|只有)?我(?:自己|一个人)?|自己|一个人)(?:一个人)?[。！!\s]*$", Loose);
    private static readonly Regex NxNobody = new(@"^(?:ok(?:ay)?|no|nope|yes|yeah|yep|sure|cool|great|nice|thanks?|thank\s+you|sorry|nobody|no\s+one|none|nothing|why|what|when|where|how|who|which|hi|hello|hey|bye|me|just\s+me|myself|alone|maybe|later|never\s*mind|cancel|delete|remove|undo|stop|wait|done|good|fine|right|really|monday|tuesday|wednesday|thursday|friday|saturday|sunday|today|tomorrow|tonight|january|february|march|april|may|june|july|august|september|october|november|december|everyone|everybody|all|both|help|please|not\s+.*|i\s+.*|same.*|the\s+.*|add|move|make|and|or|so|then|also)$|^(?:小(?:测|时|事|心|组|结|灯|吃|便|睡|考)|老(?:样子|地方|规矩|时间|家)|阿姨?吗)", Loose);
    private static readonly Regex NxNameEn = new(@"^\s*(?:(?:it['’]?s|it\s+is|its|that['’]?s|just|only|me\s+and|with|[Aa]dd|[Ii]nvite|[Ii]nclude|[Ii]t['’]?s|[Ww]ith|[Mm]e\s+and|[Pp]ut)\s+)*(?<w>[A-Z][\p{L}'’.-]{1,15}(?:(?:\s+and\s+|\s*,\s*|\s+)[A-Z][\p{L}'’.-]{1,15}){0,3})\s*[.!]*\s*$", RegexOptions.CultureInvariant),
        NxNameZh = new(@"^(?:是|就|还有|有|我和|我跟|[，,\s])*(?<w>(?:小|阿|老)[\u4e00-\u9fff]{1,2}(?:(?:和|跟|、)(?:小|阿|老)[\u4e00-\u9fff]{1,2}){0,3}|[\u4e00-\u9fff]{1,2}(?:老师|教授|同学|学长|学姐)|我?(?:妈妈?|爸爸?|组员们?|室友们?|同学们?|朋友们?|爸妈|家人))[。！!\s]*$", RegexOptions.CultureInvariant);

    /// <summary>"with Ben", or only "Ben", 「小林」, 「组员」 right after it was asked who it is: said as "with …".</summary>
    private static string? WhoSaid(string message, bool english)
    {
        if ((english ? CsWithEn : CsWithZh).IsMatch(message)) return message;
        return (english ? NxNameEn : NxNameZh).Match(message) is { Success: true } m && !NxNobody.IsMatch(m.Groups["w"].Value) ? (english ? "with " : "和") + m.Groups["w"].Value.Trim() : null;
    }

    /// <summary>"22:00" from 「十点」 of a thing that starts at seven in the evening, as the two hours together: "7pm to 10pm".</summary>
    private static string? EndAt(string words, TimeOnly start, bool english)
    {
        words = words.Trim();
        var from = start.ToTimeSpan();
        if (Regex.IsMatch(words, @"^(?:midnight|半夜|午夜|零点|(?:晚上|半夜|夜里)\s*(?:十二|12)\s*点)$", Loose)) return english ? $"{Plainly(start, true)} to midnight" : $"{Plainly(start, false)}到晚上12点";
        // "until 1am", 「到凌晨一点」 of a party at nine in the evening: the night after it, and not one in the morning of that day
        if (start.Hour >= 17 && Regex.Match(words, english ? @"^(?<h>1[0-2]|[1-9])(?<m>[:.][0-5]\d)?\s*a\.?m\.?$" : @"^(?:凌晨|半夜|夜里)\s*(?<h>\d{1,2}|[一二两三四五六])\s*点(?<m>半)?钟?$", Loose) is { Success: true } night
            && (int.TryParse(night.Groups["h"].Value, out var nightHour) ? nightHour : SpokenTimes.NumberIn(night.Groups["h"].Value) ?? 0) is >= 1 and <= 5)
            return english ? $"{Plainly(start, true)} to {words}" : $"{(start.Hour < 18 ? "下午" : "晚上")}{start.Hour - 12}点{(start.Minute == 0 ? string.Empty : start.Minute + "分")}到{words}";
        if (IntentFrame.EndAfter(words, start.ToString("HH:mm", CultureInfo.InvariantCulture), english) is not { } at || !TimeOnly.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.None, out var until)) return null;
        return RelativeDates.SpanWords((int)from.TotalMinutes, (int)until.ToTimeSpan().TotalMinutes, english);
    }

    /// <summary>The new day or hours that a few words say, seen from where the thing stands: "the day after", "until 10pm", "friday", 「三点」. Null when they say something else.</summary>
    /// <param name="moved">Where it would be is another place than where it is: the hours are said as well.</param>
    /// <param name="bare">Only a day or an hour with nothing else in it.</param>
    /// <summary>A change of the thing of that name is waiting to be confirmed.</summary>
    private bool ChangeWaitsFor(string name) => name.Length > 1 && Gate.Pending().Any(p => p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate or BuiltinTools.TargetTasksUpdate } c] && ((Field(c.Payload, "title") ?? string.Empty).Contains(name, StringComparison.OrdinalIgnoreCase) || p.Title.Contains(name, StringComparison.OrdinalIgnoreCase)));

    private string? AfterWhat(string message, DateTime day, TimeOnly? start, TimeOnly? end, bool english, bool moved = false, bool bare = false)
    {
        string At(DateTime on, TimeOnly? from, TimeOnly? to) => DayText(on, english) + (from is not { } f ? string.Empty : (english ? " " : string.Empty) + (to is { } t && t > f && RelativeDates.SpanWords((int)f.ToTimeSpan().TotalMinutes, (int)t.ToTimeSpan().TotalMinutes, english) is { } both ? both : (english ? "at " : string.Empty) + Plainly(f, english)));
        var said = message.Trim();
        if ((english ? NxDayEn : NxDayZh).Match(said) is { Success: true } far)
            return At(day.AddDays(far.Groups["week"].Success ? 7 : far.Groups["prev"].Success ? -1 : 1), moved ? start : null, moved ? end : null);
        if (start is { } since && (english ? NxUntilEn : NxUntilZh).Match(said) is { Success: true } until && EndAt(until.Groups["e"].Value, since, english) is { } span) return $"{DayText(day, english)}{(english ? " " : string.Empty)}{span}";
        if (!moved && !bare) return null;
        // "what about 3", 「周五呢」
        if (moved && (english ? NxAboutEn : NxAboutZh).Match(said) is { Success: true } about) said = about.Groups["v"].Value.Trim();
        if (moved && (english ? NxMeantEn : NxMeantZh).Match(said) is { Success: true } meant && (SaysDay(meant.Groups["d"].Value) || HourSaid.IsMatch("at " + meant.Groups["d"].Value))) said = meant.Groups["d"].Value.Trim();
        if (said.Length > 40) return null;
        if (moved && start is { } first && ShiftSaid(said) is var (time, days))
        {
            var to = day.Add(first.ToTimeSpan()).Add(time).AddDays(days);
            var length = end is { } last && last > first ? last - first : (TimeSpan?)null;
            return At(to.Date, TimeOnly.FromDateTime(to), length is { } l && to.TimeOfDay + l < TimeSpan.FromHours(24) ? TimeOnly.FromDateTime(to.Add(l)) : null);
        }

        if (moved && start is { } its && LongAlone(said) is > 0 and < 24 * 60 and var minutes && its.ToTimeSpan().Add(TimeSpan.FromMinutes(minutes)) < TimeSpan.FromHours(24)) return At(day, its, its.AddMinutes(minutes));
        var hour = Regex.IsMatch(said, @"^(?:at\s+)?\d{1,2}(?:[:.]\d{2})?$", Loose) || HourSaid.IsMatch((english ? "at " : string.Empty) + said) || BareHourIn(said) is not null;
        var on = SaysDay(said);
        if (!hour && !on || !OnlyWhen(HalfWords.Replace(IntentFrame.WithMonth(english && hour && !on ? "at " + Regex.Replace(said, @"^at\s+", string.Empty, Loose) : said, FrameClock().Date), " "))) return null;
        if (bare && english && Regex.IsMatch(said, @"^\d{1,2}$")) return null;
        said = Regex.Replace(said, @"^(?:on|at|to)\s+|(?:吧|好了)+$", string.Empty, Loose).Trim();
        if (hour && !on) return moved ? $"{DayText(day, english)}{(english ? " at " : string.Empty)}{said}" : said;
        return on && !hour && moved && start is { } same ? english ? $"{said} at {Plainly(same, true)}" : said + Plainly(same, false) : said;
    }

    // while a question of the program's is open ------------------------------------------------------------------------------------------------------------------------------------------------

    private static readonly Regex
        // "how about badminton" is a name only when a name was asked for
        NxSuggested = new(NxLeadEn + @"(?:let['’]?s\s+say|(?:what|how)\s+about)\s+(?!(?:it|that|this|you|me|on|at|the\s+(?:day|week)|\d|(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|today|next|noon|half)\b)(?<n>[^\n?]{2,60}?)\s*[?.!]*\s*$", Loose),
        NxCalledEn = new(NxLeadEn + @"(?:(?:call|name|title)\s+it|let['’]?s\s+call\s+it|(?:the\s+name\s+is|it['’]?s\s+(?:called|named)|it\s+is\s+(?:called|named)))\s+(?<n>[^\n?]{2,60}?)(?:\s+(?:please|pls|then|for\s+now))*\s*[.!]*\s*$", Loose),
        NxCalledZh = new(NxLeadZh + @"(?:就)?(?:叫它|叫做|叫作|名字(?:叫|是)|叫)\s*(?![什啥])(?<n>[^，,。？?！!\n]{1,30}?)(?:吧|好了|就行)*[。！!\s]*$", RegexOptions.CultureInvariant),
        NxNoName = new(NxLeadEn + @"(?:(?:i\s+)?(?:really\s+)?(?:don['’]?t|do\s+not|dunno)(?:\s+(?:know|care|mind))?(?:\s+(?:yet|what\s+to\s+call\s+it))?|idk|not\s+sure(?:\s+yet)?|no\s+(?:idea|name)(?:\s+yet)?|(?:you\s+)?(?:choose|decide|pick)(?:\s+(?:one|for\s+me))?|whatever|anything|any(?:\s+name)?(?:\s+is\s+fine)?|just\s+(?:event|an?\s+(?:event|entry))|nothing\s+(?:special|yet))\s*[.!]*\s*$|"
            + NxLeadZh + @"(?:(?:我)?(?:也|还|现在)?(?:不知道|没想好|不确定|没有?定)(?:叫什么)?(?:名字)?(?:呢)?|随便(?:你|叫什么|取一?个|吧)?|(?:你)?(?:定|取|起|选)(?:一?个)?(?:名字)?吧|都行|都可以|没有?名字|先不(?:取|起)名字?)(?:吧|了|啦)*[。！!\s]*$", Loose),
        // what is no name of anything: a question about it, an order about it, another time
        NxNotAName = new(NxLeadEn + @"(?:(?:when|where|how\s+long|what\s+(?:time|day|date))(?:['’]?s|\s+is|\s+was)\s+(?:it|that)(?:\s+(?:again|on|at))?|what\s+(?:time|day|date)(?:\s+(?:then|again|now))?|why(?:\s+not)?|who(?:['’]?s|\s+is)?\s+(?:it\s+with|coming)|with\s+who|(?:can|could)\s+(?:i|we|you)\s+(?:move|change|check|remind\s+me|do)(?:\s+(?:it|that|again))?|(?:can\s+you\s+)?(?:check|look)\s+again|are\s+you\s+sure|remind\s+me(?:\s+about\s+(?:it|that))?|tell\s+(?:me\s+more|(?:my|the)\s+\w+(?:\s+about\s+it)?)|let\s+(?:them|him|her)\s+know|(?:it|that)(?:['’]?s|\s+is)\s+done|mark\s+it\s+as\s+done|how\s+(?:many|much)(?:\s+\w+){0,3}|anything\s+else|what\s+else|make\s+it\s+(?:shorter|longer)|is\s+it\s+too\s+late|what\s+do\s+you\s+mean|(?:in\s+the\s+)?(?:morning|afternoon|evening)|the\s+week\s+after)\s*[?.!]*\s*$|"
            + NxLeadZh + @"(?:(?:它|这个|那个)?(?:是)?(?:什么时候|几点|哪天|在哪(?:里|儿)?|多久|要多久)(?:来着|呢|啊)?|为什么|和谁(?:一起)?|(?:能|可以|能不能)改(?:一下)?(?:时间)?吗|再(?:查|看|确认)(?:一下|一遍)?|(?:你)?确定吗|(?:到时候)?提醒我(?:一下)?|(?:帮我)?(?:跟|告诉|通知)(?:组员|大家|他们)(?:说)?(?:一声|一下)?|做完了|标成(?:做完了?|完成)|还有(?:别的|什么)?(?:吗|呢)?|一共(?:几|多少)个?|(?:改|弄)?(?:短|长)一?点|什么意思|来得及吗|早上|上午|中午|下午|晚上)(?:吧|了)*[？?。！!\s]*$", Loose);

    /// <summary>
    /// What is said while the name is asked for and is no name (12-25): "until 10pm" was put down as an entry called "until", "at 9pm" as one called "at", and "cancel that", "the day after" and 「再查一下」 under those very
    /// words. A refusal ends it, a place, a length and another time are kept and the name is asked again, and "I don't know yet" gets a plain name.
    /// </summary>
    private async Task<(ChatReply? Reply, string Message)> NoNameYetAsync(string message, OpenFrame open, bool english, CancellationToken ct)
    {
        // 「再提醒我还书」, "also remind me to call mum": another thing, and the one without a name is left out and said so (it became the name of the first, 3B, 12-26)
        if (NxAlsoRemind.IsMatch(message))
        {
            _frame = null;
            _putAway = (FrameMessages.T302(), _turnNo);
            return (null, message);
        }

        if ((english ? CsYesEn : CsYesZh).IsMatch(message) || (english ? NxYesEn : NxYesZh).IsMatch(message)) return (Wait(open, "title", FrameMessages.T3()), message);
        if ((english ? NxNoEn : NxNoZh).IsMatch(message) || (english ? NxDeleteEn : NxDeleteZh).IsMatch(message)) return (null, english ? "never mind" : "算了");
        if ((english ? NxCalledEn : NxCalledZh).Match(message) is { Success: true } called || english && (called = NxSuggested.Match(message)).Success) return (null, called.Groups["n"].Value.Trim().Trim('"', '“', '”', '「', '」'));
        if (NxNoName.IsMatch(message) && !open.IsTask && open.Title.Length == 0)
        {
            open.Title = english ? "event" : "日程";
            var step = await NextStepAsync(open, open.Said, ct).ConfigureAwait(false);
            return (step with { Answer = step.Answer + "\n" + FrameMessages.T284() }, message);
        }

        if (!open.IsTask && !AsksByForm(message))
        {
            var kept = true;
            var start = TimeOnly.TryParse(open.Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : (TimeOnly?)null;
            // "actually make it an hour earlier", 「改早一个小时」 (3B sent it to the tools, 12-26)
            var words = english ? Regex.Replace(Regex.Replace(message.Trim(' ', '.', '!'), @"^(?:(?:and|so|ok(?:ay)?|maybe|sorry|no|actually)[,\s]+)*(?:(?:make|move|put|push|bring|shift|change|set)\s+(?:it|that)\s+(?:to\s+)?(?=(?:an?|one|two|three|half|\d)\b[^,]*\b(?:earlier|later)\b))?", string.Empty, Loose), @"^(?:start(?:ing|s)?|begin(?:ning|s)?)\s+(?:at|from|around)\s+(?=\d|noon|midnight)", "at ", Loose) : message.Trim(' ', '。', '！');
            // "at 9" of a thing whose half of the day was said already, or with the half that the old hour has
            if (english && Regex.IsMatch(words, @"^(?:at|from|around|about)\s+(?:1[0-2]|0?[1-9])(?:[:.][0-5]\d)?$", Loose))
            {
                var part = open.Half is { Length: > 0 } half0 ? Regex.IsMatch(half0, "morning|早|上午", Loose) ? " am" : " pm" : start is { Hour: var h0 } ? h0 < 12 ? " am" : " pm" : string.Empty;
                words += part;
            }
            else if (!english && Regex.Match(words, @"^(?:大概|差不多|就|从|是|[，,\s])*(?<h>(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*点(?:半|一刻|三刻|钟)?)(?:开始|出发|左右)?(?:吧)?$", RegexOptions.CultureInvariant) is { Success: true } bare)
                words = (open.Half is { Length: > 0 } halfZh && Regex.IsMatch(halfZh, "早|上午|中午|下午|傍晚|晚|夜", Loose) ? halfZh : start is { Hour: var hZh } ? hZh < 12 ? "上午" : hZh < 18 ? "下午" : "晚上" : string.Empty) + bare.Groups["h"].Value;

            if (LongAlone(message) is > 0 and < 24 * 60 and var minutes && !SaysWhen(message)) open.Takes = minutes;
            else if ((english ? NxUntilEn : NxUntilZh).Match(message) is { Success: true } until && open.Start is { Length: 5 } && IntentFrame.EndAfter(until.Groups["e"].Value.Trim(), open.Start, english) is { } end) (open.End, open.EndAssumed, open.Takes) = (end, false, null);
            else if (PlaceAlone(message) is { } place && !SaysDay(message)) open.Place = Regex.Replace(place, @"^the\s+", string.Empty, Loose);
            else if (open.Date is { } day && (english ? NxDayEn : NxDayZh).Match(message) is { Success: true } far) open.Date = day.AddDays(far.Groups["week"].Success ? 7 : far.Groups["prev"].Success ? -1 : 1);
            else if (start is { } from && ShiftSaid(words) is var (time, days) && open.Date is { } on && ContentOf(ShiftBy.Replace(words, " ")).Length == 0)
            {
                var to = on.Add(from.ToTimeSpan()).Add(time).AddDays(days);
                var length = TimeOnly.TryParse(open.End, CultureInfo.InvariantCulture, DateTimeStyles.None, out var stops) && stops > from ? stops - from : TimeSpan.FromHours(1);
                (open.Date, open.Start, open.End) = (to.Date, to.ToString("HH:mm", CultureInfo.InvariantCulture), to.TimeOfDay + length < TimeSpan.FromHours(24) ? to.Add(length).ToString("HH:mm", CultureInfo.InvariantCulture) : "23:59");
            }
            // "at 9pm": the hour, and no entry called "at"
            else if (open.Date is not null && !SaysDay(words) && ImageEvents.TimeOf(words) is { AmPmUnclear: false } hour && OnlyWhen(words)) (open.Start, open.End, open.EndAssumed) = (hour.Start, hour.End, hour.EndAssumed);
            else kept = false;
            if (kept) return (Wait(open, "title", PromptLanguage.A("记下了。", "Noted. ", "Sudah dicatat. ") + FrameMessages.T3()), message);
        }

        return NxNotAName.IsMatch(message) ? (Wait(open, "title", FrameMessages.T3()), message) : (null, message);
    }

    private static readonly Regex NxAlsoRemind = new(@"^\s*(?:(?:and|also|plus|then|oh)[,\s]+)+(?:please\s+)?remind\s+me\s+(?:to|about)\s+\S|^(?:(?:再|另外|还有|对了|顺便|也)[，,\s]*)+(?:帮我|请|要)?提醒我(?!一下?[。！!\s]*$)\S{2}", Loose);

    private static readonly Regex NxOfIt = new(NxLeadEn + @"(?:(?:how\s+long|where|when|who)(?:['’]?s|\s+is|\s+does|\s+will)?\s+(?:it|that)(?:\s+(?:take|last|with|be|at))?|who(?:['’]?s|\s+is)?\s+(?:it\s+with|coming)|how\s+(?:many|much)\s+(?:is|are)\s+(?:it|that|there)(?:\s+worth)?|what\s+time\s+(?:is\s+it|then)|what\s+(?:time|day)\s+then)\s*\?*\s*$", Loose);

    private int _halfOfShown;   // the turn that goes on from a change that waits

    /// <summary>The sentence before said this hour of the clock and no half of the day.</summary>
    private static bool HourWithoutHalf(string said, TimeOnly at)
    {
        if (said.Length is 0 or > 80 || Regex.IsMatch(said, @"早|上午|中午|午|傍晚|晚|夜|凌晨|\b(?:am|pm|morning|noon|afternoon|evening|night|tonight|midnight)\b|\d\s*[ap]\.?m\b", Loose)) return false;
        var h = (at.Hour + 11) % 12 + 1;
        var zh = new[] { "", "一", "两", "三", "四", "五", "六", "七", "八", "九", "十", "十一", "十二" }[h] + (h == 2 ? "|二" : string.Empty);
        return Regex.IsMatch(said, $@"(?<![\d:：/.-])0?{h}\s*(?:[:：]\d{{2}}|点)|(?<![一二两三四五六七八九十])(?:{zh})点|\b(?:at|to|by|around|from)\s+{h}(?:[:.]\d{{2}})?\b(?!\s*(?:/|th|st|nd|rd|days?|weeks?|hours?|minutes?))|\b{h}\s*o['’]?clock", Loose);
    }

    private static bool NxInHalf(TimeOnly? at, string half) => at is { Hour: var h } && (Regex.IsMatch(half, "morning|早|上午", Loose) ? h < 12 : Regex.IsMatch(half, "noon|中午", Loose) && !Regex.IsMatch(half, "after", Loose) ? h is >= 11 and <= 13 : Regex.IsMatch(half, "afternoon|下午", Loose) ? h is >= 12 and < 18 : h >= 17);

    private static readonly Regex NxUndo = new(@"\bundo\b|撤销|撤回", Loose);

    /// <summary>A word for changing stands in it: it is an order, and not only a day.</summary>
    private static readonly Regex NxVerb = new(@"改|换|挪|推|调|移|放|定[在到]|提前|延|安排|\b(?:move|change|make|push|put|shift|reschedule|set|switch|bring|postpone|delay)\b", Loose);

    private static readonly Regex NxDecided = new(@"^\s*(?:(?:yes|yeah|yep|sure|ok(?:ay)?|alright|great|good|fine)\b[,.!\s]+(?!\s*$)|let['’]?s\s)|\bthen\s*[.!]*\s*$|^(?:好的?|行|可以|嗯+|是的?|对)[，,。\s]*(?=\S)|^(?:那)?就(?!是)|^那[^，,。？?]{1,12}吧[。！!\s]*$", Loose);

    private static readonly Regex NxDrops = new(@"cancel|undo|forget|scrap|mind|nvm|取消|撤|算了|当我没说|不要|不用", Loose);

    /// <summary>"cancel that", "delete it", 「删掉它」 while the day, the hour or the half of the day is asked for: nothing is put down; a bare "no" says so only to "which day?".</summary>
    private static bool DropsWhatIsAsked(string message, string waiting, bool english) =>
        (english ? NxDeleteEn : NxDeleteZh).IsMatch(message) || (english ? NxNoEn : NxNoZh).IsMatch(message) && (waiting == "date" || NxDrops.IsMatch(message));

    // what is told straight away -----------------------------------------------------------------------------------------------------------------------------------------------------------

    private static readonly Regex
        NxRemindEn = new(NxLeadEn + @"(?:(?:can|could|will)\s+you\s+)?(?:please\s+)?(?:remind\s+me(?:\s+(?:about|of)\s+(?<x>[^,.?!\n]{2,50}?))?|(?:set|give|send)\s+(?:me\s+)?a\s+(?:reminder|notification)(?:\s+(?:for|about)\s+(?<x>[^,.?!\n]{2,50}?))?|don['’]?t\s+(?:let\s+me\s+forget|forget\s+to\s+remind\s+me)(?:\s+(?:about\s+)?(?<x>[^,.?!\n]{2,50}?))?)(?:\s+(?:again|please|pls|then|too|as\s+well|later))*\s*[?.!]*\s*$", Loose),
        NxRemindZh = new(NxLeadZh + @"(?:(?:你|再|也|要|会|能|可以|请|帮我|给我|记得|到时候?|回头|麻烦你?)[，,\s]*)*(?:(?:提醒|通知)(?:一下)?我(?:一下|一声)?(?<x>[^，,。？?！!\n]{0,20}?)|(?:设|弄|加|定)(?:一?个)(?<x>[^，,。？?！!\n]{0,16}?)(?:的)?提醒)(?:吧|啊|哦|吗)?[。！!？?\s]*$", RegexOptions.CultureInvariant),
        NxRemindToEn = new(NxLeadEn + @"(?:(?:can|could)\s+you\s+)?(?:please\s+)?remind\s+me\s+(?:again\s+)?to\s+(?<x>[^,.?!\n]{3,50}?)(?:\s+(?:again|please|pls))*\s*[.!]*\s*$", Loose),
        NxItself = new(@"^(?:it|that|this|them|这个|那个|它|这件事|那件事|这事|一下|一声)?$", Loose),
        NxWhoEn = new(NxLeadEn + @"(?:who(?:['’]?s|\s+is|\s+are|\s+else\s+is|\s+will\s+be|\s+else)?\s+(?:it\s+with|that\s+with|i\s+with|coming|going|(?:going\s+to\s+be\s+)?there|attending|invited|with\s+me|in\s+it)(?:\s+(?:again|too|with\s+me))?|with\s+(?:who|whom)|who\s+(?:am\s+i|are\s+we)\s+(?:meeting|seeing|going\s+with)|who\s+with)\s*\?*\s*$", Loose),
        NxWhoZh = new(NxLeadZh + @"(?:它|这个|那个|是|都|还|我|要)*(?:(?:和|跟|与)(?:谁|哪些人|什么人)(?:一起|一块儿?)?(?:去|来|吃|开|见|见面|约的?)?(?:的)?|(?:都|还)?有(?:谁|哪些人|什么人|几个人)(?:去|来|参加|在)?|(?:几|多少)个?人(?:去|来|参加)?|谁(?:会|要)?(?:去|来|参加))(?:啊|呢|来着|呀)?[？?。\s]*$", RegexOptions.CultureInvariant),
        NxHasWho = new(@"\bwith\s+\S|[和跟与同]", Loose),
        NxOnlyShift = new(@"^\s*(?:(?:and|or|maybe|make\s+it|move\s+it|push\s+it|ok(?:ay)?|no|just)[,\s]+)*(?:an?|one|two|three|four|five|\d{1,2}|half\s+an)\s+(?:days?|weeks?|hours?|hrs?|minutes?|mins?)\s+(?:later|earlier)\s*[.!]*\s*$|^(?:就|那|再|往后|推迟|推后|晚|早|提前|往前|[，,\s])+(?:一|二|两|三|四|五|六|七|半|\d{1,2})\s*个?(?:天|周|星期|礼拜|小时|钟头|分钟)(?:吧|好了)?[。！!\s]*$", Loose);

    /// <summary>What is told straight away of the thing told last: that it is there and when its reminder comes, who comes along, how many there are.</summary>
    private async Task<(ChatReply? Reply, string Message)?> NextToldAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 80) return null;
        var before = _turnNo - 1;
        var many = _dayListed is { Count: > 1 } lines && _listedTurn == before ? lines : null;
        if (_planMadeAt == before && PendingStudyPlan() is not null && (english ? NxYesEn : NxYesZh).IsMatch(message)) return (FrameReply(FrameMessages.T283Plan()), message);

        // "Nobody", 「没有谁」 after "who is it with?": nothing to note
        if (_whoOf is var (_, askedWho) && askedWho == before && NxAlone.IsMatch(message)) return (FrameReply(FrameMessages.T68()), message);
        // "remind me about all of them", 「都提醒我」: tasks on the day before and on the day, entries by the one setting
        if ((english ? NxAllRemindEn : NxAllRemindZh).IsMatch(message)) return (WithSettingsButton(FrameReply(FrameMessages.T289(LeadNow())), ReminderSettingsAction), message);
        // "I'm late with the lab report", 「实验报告来不及了」: nothing is changed, and whose word it takes; "it is half done": it stays open
        if ((english ? NxLateWithEn : NxLateWithZh).Match(message) is { Success: true } lateWith && await SaidThingAsync(lateWith.Groups["x"].Value, ct).ConfigureAwait(false) is [{ Task: true } late]) return (Listed(message, FrameMessages.T255(late.Line, PlannerTools.SplitPlace(late.Title).Title.Trim()), [late.Line]), message);
        if ((english ? NxHalfDoneEn : NxHalfDoneZh).Match(message) is { Success: true } halfDone && await SaidThingAsync(halfDone.Groups["x"].Value, ct).ConfigureAwait(false) is [{ Task: true } half]) return (Listed(message, FrameMessages.T258(half.Line), [half.Line]), message);

        // "end the group meeting at 5pm": the words the program itself gives as an example
        if (english && NxEndEn.Match(message) is { Success: true } ends && ends.Groups["x"].Success && !Regex.IsMatch(ends.Groups["x"].Value, "^(?:it|that|this)$", Loose) && await SaidThingAsync(ends.Groups["x"].Value, ct).ConfigureAwait(false) is [{ Task: false } thing]
            && FxClock(FxHours.Match(thing.Line).Groups["a"]) is { } from && EndAt(ends.Groups["e"].Value, from, true) is { } span) return (null, $"move the {PlannerTools.SplitPlace(thing.Title).Title.Trim()} to {DayText(thing.Day, true)} {span}");

        // "remind me about it", 「提醒我」, "remind me about the group meeting", "remind me to return the library book" with that task there
        var remind = (english ? NxRemindEn : NxRemindZh).Match(message);
        var toDo = english && !remind.Success ? NxRemindToEn.Match(message) : Match.Empty;
        if (remind.Success || toDo.Success)
        {
            var x = (remind.Success ? remind : toDo).Groups["x"].Value.Trim();
            if (!SaysDay(x) && !HourSaid.IsMatch(x) && BareHourIn(x) is null && !TmRemindLater.IsMatch(x) && !LeadRequest.IsMatch(message))
            {
                var bare = NxItself.IsMatch(x);
                if (bare && many is not null) return (FrameReply(FrameMessages.T88()), message);
                var there = bare ? [] : await SaidThingAsync(x, ct).ConfigureAwait(false);
                if (!bare && there.Count == 0 && !english) there = await SaidThingAsync(Regex.Replace(x, "^(?:要|去|记得|别忘了?|不要忘了?|得|关于)+", string.Empty), ct).ConfigureAwait(false);
                // 「提醒我还书」 is the task 「还图书馆的书」
                if (!bare && there.Count == 0) there = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task && (ShortFor(x, a.Title) || LooselyCalled(x, [a.Title]) is not null)).Select(a => (a.Title, a.Task, a.Line, a.Day)).ToList();
                if (bare && await ThingNowAsync(ct).ConfigureAwait(false) is { Card: null } it) return (Listed(message, FrameMessages.T88Line(it.Line) + "\n" + HowReminded(it.Task, it.Line), [it.Line]), message);
                if (there is [var one] && !one.Line.Contains(DayMessages.T177(), StringComparison.Ordinal)) return (Listed(message, FrameMessages.T88Line(one.Line) + "\n" + HowReminded(one.Task, one.Line), [one.Line]), message);
            }
        }

        if ((english ? NxWhoEn : NxWhoZh).IsMatch(message))
        {
            if (many is not null) return (FrameReply(FrameMessages.T88()), message);
            if (await ThingNowAsync(ct).ConfigureAwait(false) is { Task: false } of)
            {
                if (NxHasWho.IsMatch(of.Name)) return (Listed(message, FrameMessages.T88Line(of.Line), [of.Line]), message);
                _whoOf = (of.Name, _turnNo);
                return (Listed(message, FrameMessages.T283(of.Line), [of.Line]), message);
            }
        }

        // "with Ben" right after an entry was told or moved: what it would be called is shown, with the button
        if ((english ? CsWithEn : CsWithZh).IsMatch(message) && many is null && !(_whoOf is var (_, whoAt) && whoAt == before) && await FocusAsync(1, ct).ConfigureAwait(false) is { Task: false, Card: null } told && WithThem(message, english, told.Name) is { } withThem && !AsksByForm(message))
        {
            (_heldBack, _offeredTurn) = ((english ? $"rename the {told.Name} to {withThem}" : $"把{told.Name}改名叫{withThem}", _turnNo), _turnNo);
            return (Listed(message, FrameMessages.T283Name(told.Line, withThem), [told.Line]) with { Choices = [FrameMessages.LikeThat()] }, message);
        }

        // 「看牙医的时候提醒我」: one setting for all of them
        if (!english && NxAtThatTime.Match(message) is { Success: true } then && await SaidThingAsync(then.Groups["x"].Value, ct).ConfigureAwait(false) is [{ Task: false } then1]) return (Listed(message, FrameMessages.T88Line(then1.Line) + "\n" + HowReminded(false, then1.Line), [then1.Line]), message);
        // "how long will the lab report take": nothing says that of a task
        if ((english ? NxTakesEn : NxTakesZh).Match(message) is { Success: true } takes && takes.Groups["x"].Value.Trim() is { Length: > 0 } what0)
        {
            var (line, name) = (string.Empty, string.Empty);
            if (NxItself.IsMatch(what0)) { if (await FocusAsync(2, ct).ConfigureAwait(false) is { Task: true, Card: null } last) (line, name) = (last.Line, last.Name); }
            else if (await SaidThingAsync(what0, ct).ConfigureAwait(false) is [{ Task: true } work]) (line, name) = (work.Line, PlannerTools.SplitPlace(work.Title).Title.Trim());
            if (line.Length > 0) return (Listed(message, FrameMessages.T285(line, name), [line]), message);
        }

        if (many is not null)
        {
            if ((english ? NxCountEn : NxCountZh).IsMatch(message) || (english ? NxElseEn : NxElseZh).IsMatch(message)) return (Listed(message, FrameMessages.T283Count(many.Count, many), many), message);
            if (NxNotThat.IsMatch(message) || NxWhereLong.Match(message) is { Success: true } what && what.Groups["l"].Success || (english ? NxMayIEn : NxMayIZh).IsMatch(message) || (english ? NxLongerEn : NxLongerZh).IsMatch(message) || NxWhatTime.IsMatch(message)) return (FrameReply(FrameMessages.T88()), message);
        }

        // "not that one", 「不是那个」 after one entry was told: which one it is, is asked
        if (NxNotThat.IsMatch(message) && _lastAtOnce?.Turn != before && !(_heldBack is var (_, shownAt) && shownAt == before) && await FocusAsync(1, ct).ConfigureAwait(false) is { Card: null }) return (FrameReply(FrameMessages.T88()), message);
        // "an hour later", "not that one" with nothing they could be about: a page of the guide on reminders was opened
        if ((NxOnlyShift.IsMatch(message) || NxNotThat.IsMatch(message)) && many is null && _changeWhen is null && _otherTime is null && !(_heldBack is var (_, heldAt) && _turnNo - heldAt <= 2) && _lastAtOnce?.Turn != before && !(CurrentFrame is { } open && PendingStaged(open).Count > 0) && !(_changeAsk is { } unanswered && _turnNo - unanswered.Turn == 1)
            && await FocusAsync(3, ct).ConfigureAwait(false) is null && (!NxOnlyShift.IsMatch(message) || await FocusAsync(4, ct, kept: true).ConfigureAwait(false) is null)) return (FrameReply(FrameMessages.T88()), message);
        return null;
    }

    private static readonly Regex
        NxAtThatTime = new(NxLeadZh + @"(?<x>[^，,。？?！!\n]{2,14}?)(?:快)?(?:开始|到)?(?:的)?(?:时候|时)(?:再|就|要|记得|到时候?)?(?:提醒|通知|叫)(?:一下)?我(?:一下|一声)?(?:吧|哦)?[。！!\s]*$", RegexOptions.CultureInvariant),
        NxTakesEn = new(NxLeadEn + @"how\s+(?:long|many\s+hours|much\s+time)\s+(?:will|does|would|should|do\s+i\s+need\s+for|is\s+needed\s+for)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{2,40}?)(?:\s+(?:take(?:\s+me)?|need))?\s*\?*\s*$", Loose),
        NxTakesZh = new(NxLeadZh + @"(?:写|做|完成|弄)(?:完)?(?<x>[^，,。？?！!\n]{1,14}?)(?:要|得|需要|大概|花)+(?:多久|多长时间|几个?小时|多少时间)[？?。\s]*$|" + NxLeadZh + @"(?<x>[^，,。？?！!\n]{2,14}?)(?:要|得|需要|大概)*(?:写|做|弄|花)(?:多久|多长时间|几个?小时|多少时间)[？?。\s]*$", RegexOptions.CultureInvariant);

    /// <summary>The thing told last; right after "When should it move to?" the one that was asked about.</summary>
    private async Task<FocusThing?> ThingNowAsync(CancellationToken ct) => await FocusAsync(2, ct).ConfigureAwait(false)
        ?? (_changeWhenAt == _turnNo - 1 && _changeWhen is { } when ? await StandsNowAsync(BareTitle(when.Target), when.Target.Date, _turnNo, ct).ConfigureAwait(false) : null);

    /// <summary>What reminds of a thing that is there: an entry before it starts, a task on the day before and on the day, an all-day entry not at all.</summary>
    private string HowReminded(bool task, string line) => task ? FrameMessages.T217() : Regex.IsMatch(line, @"\d{1,2}:\d{2}") ? FrameMessages.T12Written(LeadNow()) : FrameMessages.T13();
}

public static partial class FrameMessages
{
    /// <summary>12-26: the thing whose name was asked for is left out, because another one was said.</summary>
    public static string T302() => PromptLanguage.A("前面那条还没有名字，所以没有加。要加，就连名字一起再说一次。", "The one before has no name yet, so it was not added. To add it, say it again with its name.", "Perkara sebelum ini belum mempunyai nama, jadi tidak ditambah. Untuk menambahnya, nyatakan sekali lagi bersama namanya.");

    /// <summary>12-25: "who is it with?", 「和谁一起」.</summary>
    public static string T283(string line) => PromptLanguage.A($"日历里只记了名字、时间和地点，没有记和谁一起：{line}。告诉我是谁，我可以写进名字里，比如「把名字改成…」。",
        $"The calendar only has the name, the time and the place, not who comes along: {line}. Tell me who it is and I can put it into the name, for example \"call it … with Mia\".",
        $"Kalendar hanya menyimpan nama, masa dan tempat, bukan orang yang turut serta: {line}. Beritahu saya siapa orangnya, dan saya boleh memasukkannya ke dalam nama entri, contohnya \"call it … with Mia\".");

    /// <summary>"with Ben" said of an entry that is there: how it would be called.</summary>
    public static string T283Name(string line, string name) => PromptLanguage.A($"日历里没有「和谁一起」这一栏，可以写进名字里：改成「{name}」。现在没有改：{line}。", $"The calendar has no line for who comes along, but it can go into the name: \"{name}\". Nothing is changed yet: {line}.", $"Kalendar tidak mempunyai ruang untuk orang yang turut serta, tetapi orangnya boleh dimasukkan ke dalam nama entri: \"{name}\". Belum ada apa-apa yang diubah: {line}.");

    public static string T283Count(int count, IReadOnlyList<string> lines) => PromptLanguage.A($"一共 {count} 条：", $"{count} in all:", $"Jumlahnya {count}:") + "\n" + string.Join("\n", lines.Take(12).Select(l => "- " + l));

    /// <summary>A yes to a study plan that waits: pressing the button does it.</summary>
    public static string T283Plan() => PromptLanguage.A($"学习计划还在等你确认：点卡片上的「{InterfaceNames.Confirm}」才写进日历。", $"The study plan is still waiting: click \"{InterfaceNames.Confirm}\" on its card to write it.", $"Pelan belajar masih menunggu: klik \"{InterfaceNames.Confirm}\" pada kadnya untuk memasukkannya ke dalam kalendar.");

    /// <summary>No name yet: it is put down under a plain one.</summary>
    public static string T284() => PromptLanguage.A("名字还没定，先叫「日程」；想好了说「名字改成…」就行。", "It has no name yet, so it is called \"event\" for now. When you know it, say \"call it …\".", "Entri ini belum mempunyai nama, jadi buat masa ini dinamakan \"event\". Apabila anda tahu namanya, taip \"call it …\".");

    /// <summary>12-25: how long a task will take is written nowhere; how to keep time for it.</summary>
    public static string T285(string line, string name) => PromptLanguage.A($"要花多久，这里没有记，我不猜：{line}。想留时间做，说「周六上午九点给{name}留两个小时」就行。",
        $"How long it will take is not noted here, and I will not guess: {line}. To keep time for it, say for example \"put 2 hours for the {name} on Saturday at 9am\".",
        $"Tempoh yang diperlukan tidak dicatat di sini, dan saya tidak akan meneka: {line}. Untuk menyediakan masa, taip contohnya \"put 2 hours for the {name} on Saturday at 9am\".");
}
