namespace Workerborn
{
    internal enum ShoppingStyle { Browse, AskWhenGreeted, ApproachClerk }

    // The trip is already part of the world save. Looking away, opening a shop
    // or rejoining must not reroll a request, a hint or the purchase decision.
    internal sealed class CustomerDialogue
    {
        internal readonly string[] Browsing, Hints, Habits;
        internal readonly string Request, Thinking, Accept, Decline, TooDear, Likes, Another;
        private readonly int initiative, asks;

        private CustomerDialogue(int initiative, int asks, string[] browsing, string request, string[] hints,
            string thinking, string accept, string decline, string tooDear, string another, string likes, string[] habits)
        {
            this.initiative = initiative;
            this.asks = asks;
            Browsing = browsing;
            Request = request;
            Hints = hints;
            Thinking = thinking;
            Accept = accept;
            Decline = decline;
            TooDear = tooDear;
            Another = another;
            Likes = likes;
            Habits = habits;
        }

        // A stand-in brings their own voice to the counter.
        internal static string CounterGreeting(int who) => who switch
        {
            0 => "오늘은 내가 여기 있어. 밭에 나가기 전에 먹고 가려고?",
            3 => "오늘은 내가 잠시 맡았네. 손에 맞는 게 있나 들어 보게.",
            4 => "옷에 관심 있어? 소매 길이는 내가 봐 줄게.",
            5 => "빵을 구울 때면 저 골목 끝까지 냄새가 퍼진다니까.",
            6 => "막 다려 둔 옷이야. 이쪽으로 와서 한번 대 봐.",
            7 => "이 그릇은 밑을 조금 더 넓게 깎았어. 이젠 탁자에서 덜 흔들릴 거야.",
            _ => string.Empty
        };

        internal static string TrendTalk(int who, string coat) => who switch
        {
            0 => $"요새 밭일 나갈 때도 {coat} 차림이 많아. 소매가 편한가 봐.",
            1 => $"어제만 {coat} 차림을 넷이나 봤어. 나만 없는 건가?",
            2 => $"다들 {coat} 차림이더라. 난 입던 게 편해.",
            3 => $"{coat} 차림이 부쩍 늘었더군. 불티엔 좀 강한가?",
            4 => $"{coat} 차림이 온 동네에 가득해. 나도 한 벌 지으려고!",
            5 => $"빵 사러 오는 사람마다 {coat} 차림이더라.",
            6 => $"이번엔 다들 {coat} 찾잖아. 실이 벌써 바닥이야.",
            7 => $"저기 보이지? 장터가 온통 {coat} 차림이야.",
            8 => $"고갯길에서 마주친 사람들도 하나같이 {coat} 차림이더라.",
            9 => $"물가에 {coat} 차림이 자주 보이더라. 젖으면 잘 마르려나?",
            10 => $"밤엔 못 알아봤는데 아침에 보니 다들 {coat} 차림이네.",
            11 => $"세 사람 중 둘은 {coat} 차림이더라. 다들 언제 한 벌씩 맞췄지?",
            12 => $"장터가 온통 {coat} 물결이더라. 나만 나무껍질 차림이야.",
            13 => $"아까 밥 먹으러 온 사람들 봤어? 죄다 {coat} 차림이야.",
            _ => string.Empty
        };

        internal ShoppingStyle Style(MarketVisit visit)
        {
            int turn = (int)(((long)visit.departed / MarketState.Interval * 7 + visit.shop * 3) % 10);
            return turn < initiative ? ShoppingStyle.ApproachClerk :
                turn < initiative + asks ? ShoppingStyle.AskWhenGreeted : ShoppingStyle.Browse;
        }

        // Same stable order as MarketState.People. Keep the six cues in sellable item order.
        internal static readonly CustomerDialogue[] Voices =
        {
            // 에다
            new(1, 2, new[] { "밭 너머까지 냄새가 나길래 잠깐 들렀어.", "이 소맷단, 흙이 잘 털리려나?", "새로 깎은 나무 냄새가 난다." },
                "나 곧 밭에 돌아가야 해. 괜찮은 걸로 하나 골라 줄래?",
                new[] { "오늘은 밭고랑에 앉아 손으로 뚝뚝 떼어 먹고 싶어.", "밭고랑에 한참 쭈그려 앉아 있었더니 뜨끈한 국물이 당기네.",
                    "오늘만큼은 흙빛 말고, 저 하늘처럼 환한 걸 입어 보고 싶어.", "밭에서 구르고 와도 흙 묻은 티가 안 났으면 해.",
                    "새참을 내 몫만큼 덜어서 들고 나가려고.", "여럿이 먹을 걸 푸는데 자꾸 손등에 김이 닿아." },
                "음, 이거라면…", "그거 하나만 싸 줘. 밭에 가져가야지.", "오늘은 그쪽에 영 손이 안 가네.",
                "씨 살 돈은 남겨 둬야 해서…", "또 뭐가 있지?", "내가 좋아하는 거? 밭일 얘기밖에 안 나올 텐데.",
                new[] { "나는 빵이 좋아. 밭에 앉아서 한 손으로 뜯어 먹으면 되거든.", "갈색이 편해. 흙이 묻어도 티가 덜 나잖아.",
                    "새참은 꼭 내 나무 그릇에 받아. 바닥에 새싹을 새겨 뒀거든." }),
            // 로언
            new(3, 3, new[] { "어라, 여기까지 냄새를 따라왔네. 오늘은 내가 사냥감인가?", "저 옷 입고 수풀에 숨으면 보일까?", "이런 덴 꼭 구경하다가 한참을 보내게 된다니까." },
                "있잖아, 너라면 어느 쪽을 집을래? 나 혼자 고르다간 해 지겠어.",
                new[] { "몰려오는 졸음엔 바삭바삭 씹을 게 최고지!", "오늘은 사냥 얘기나 하면서 뜨거운 걸 후후 불어 먹고 싶네.",
                    "숲에서 한눈에 날 찾으려면 구름 한 점 없는 날의 빛깔이 좋겠지?", "나무에 기대면 감쪽같이 숨을 수 있을 만한 색, 없어?",
                    "오늘은 나도 한몫 얻어먹는 날이야. 담아 갈 것만 있으면 돼!", "저 깊은 솥 바닥까지 닿을 만큼 길어야 해. 건더기는 다 밑에 있거든!" },
                "오호, 이쪽이라…", "역시 물어보길 잘했네! 이걸로 할게.", "하하, 그거 말고 반대쪽도 보자.",
                "어라, 내 주머니가 이렇게 가벼웠나?", "잠깐, 옆에 것도 보자.", "맞혀 볼래? 아니, 내가 먼저 말해 버릴 것 같은데.",
                new[] { "내 사냥 가방엔 늘 빵 부스러기가 굴러다녀. 누가 다녀갔을까?", "나무껍질처럼 짙은 갈색! 사슴도 감쪽같이 속아.",
                    "긴 국자로 솥 밑을 훑어야 고기 한 점이라도 더 건지지!" }),
            // 브란
            new(0, 1, new[] { "물동이 좀 내려놓고… 잠깐 둘러볼게.", "등이 젖어도 금방 마를까.", "결이 곱네. 잘 깎았어." },
                "어느 게 나을지 모르겠네. 좀 봐 줄래?",
                new[] { "걸으면서 먹으려고. 국물은 흘려.", "오늘은 진한 국물 한 그릇이면 족해.",
                    "저 맑은 물에 비친 하늘빛. 그런 색이면 돼.", "오늘은 흙길을 걸을 거라 어두운 빛이 좋겠어.",
                    "한 손에 쏙 들어오는 걸로. 물 한 모금 마시게.", "손이 안 닿아. 멀리서도 뜰 수 있었으면 해." },
                "어디 보자.", "응. 이거면 돼.", "아냐. 지금은 그게 아니야.", "돈이 모자라네.", "다시 볼게.", "나 말이야?",
                new[] { "푹 고아 낸 고기 국물. 그거면 돼.", "해 뜨기 직전의 물빛. 그 깊은 파랑이 좋아.", "내 나무 그릇이 편해. 손에 익었어." }),
            // 도란
            new(1, 3, new[] { "불 앞에 오래 있었더니 배가 고픈 줄도 몰랐군.", "박음질 한번 꼼꼼하군.", "자루와 몸통이 맞물린 자리를 좀 보려네." },
                "내 눈으론 다 비슷해 보이는군. 자네 안목을 좀 빌릴까?",
                new[] { "화덕 곁에 돌아가야 하네. 식어도 손으로 찢어 먹을 만한 게 좋겠군.", "불을 오래 지켰으니 이번엔 속을 좀 데워야지. 고기 든 걸로.",
                    "오늘은 그을음 좀 잊고 싶군. 푸른 하늘을 닮은 옷이 있을까?", "불티가 튀어도 얼룩이 덜 보이는 짙은 흙빛을 찾네.",
                    "견습생에게 밥을 덜어 줄 작은 그릇이 하나 필요하네.", "뜨거운 데 손을 댈 순 없잖나. 자루가 긴 쪽이 좋겠군." },
                "흠, 무게가…", "쓸 만하겠군. 이걸로 주게.", "만듦새야 좋다만 오늘 쓸 곳엔 맞지 않네.",
                "오늘 품삯으론 어림없겠군.", "옆의 것도 한번 보세.", "내 취향이 궁금한가?",
                new[] { "고기 국물은 밤새 고아야 제맛이지.", "옷은 그을음이 덜 보이는 갈색이 좋더군.", "국자는 자루가 길어야지. 불 앞에 서 본 사람은 알 걸세." }),
            // 세라
            new(5, 3, new[] { "잠깐만, 이 고소한 냄새가 어디서 나나 했어.", "이리 비춰 보니 실빛이 또 달라지네.", "나뭇결도 천처럼 무늬가 다 다르구나." },
                "마침 잘 만났다! 내게 어울릴 만한 걸 하나 골라 줄래?",
                new[] { "단 게 좀 당기네. 손끝으로 찢으면 결이 보드라운 거.", "바느질하다 손이 다 얼었어. 숟가락으로 휘휘 저어 가며 먹고 싶은데.",
                    "한낮 하늘처럼 맑고 환한 옷으로 기분을 좀 내 볼까 해.", "오늘은 수놓은 노란 꽃이 도드라지도록 짙은 갈색 바탕을 찾고 있어.",
                    "두 손으로 감싸 쥐고 한 모금씩 마시고 싶어.", "팔을 뻗지 않아도 솥에서 넉넉히 떠 올릴 수 있는 건 없을까?" },
                "이거, 잠깐만 볼게.", "딱 내가 찾던 거야! 이걸로 줘.", "예쁘긴 한데… 오늘 생각했던 건 조금 달라.",
                "동전이 몇 닢 모자라네.", "어머, 다른 것도 보여 줄래?", "어떤 게 궁금해?",
                new[] { "갓 구운 빵을 결 따라 찢는 게 참 좋아.", "하늘빛 천에 흰 실로 수놓으면 구름 같거든.", "난 손잡이가 긴 국자가 좋아. 소매를 걷지 않아도 되거든." })
        };
    }
}
