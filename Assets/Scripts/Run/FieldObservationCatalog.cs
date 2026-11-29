using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>안정 ID 하나로 경로 단서의 문안과 그림을 찾는다.</summary>
public sealed class FieldObservation
{
    public string id, title, screenText, notebookText, imageName, routeId;
    public int floor;
    public string combatScreenText;

    public FieldObservation ForEncounter(bool combat)
    {
        return new FieldObservation
        {
            id = id, title = title, notebookText = notebookText, imageName = imageName,
            routeId = routeId, floor = floor, combatScreenText = combatScreenText,
            screenText = combat && !string.IsNullOrEmpty(combatScreenText) ? combatScreenText : screenText
        };
    }
}

/// <summary>06-A·16-E의 기존 9종을 승인된 2·5·8층 경로에 연결한다.</summary>
public static class FieldObservationCatalog
{
    public const string TornBasketId = "OBS_TORN_BASKET";
    public const string ForestBarricadeId = "OBS_FOREST_BARRICADE";
    private static readonly FieldObservation[] Entries =
    {
        new FieldObservation
        {
            id = "OBS_TORN_BASKET",
            floor = 2,
            routeId = "R02-A",
            title = "찢어진 바구니",
            screenText = "찢어진 바구니가 발견된다. 안쪽에서는 평범한 약초와 열매, 땔감이 쏟아져 있다.",
            combatScreenText = "전투가 끝난 자리에서 찢어진 바구니가 발견된다. 안쪽에서는 평범한 약초와 열매, 땔감이 쏟아져 있다.",
            notebookText = "주변 탐색 결과 찢어진 바구니에서 약초·열매·땔감을 확인함.",
            imageName = "RemakeV1/Clues/OBS_TORN_BASKET_v1",
        },
        new FieldObservation
        {
            id = "OBS_STONE_EDGED_SLOPE",
            floor = 2,
            routeId = "R02-B",
            title = "돌을 둘러놓은 비탈",
            screenText = "천막 뒤 비탈에 낮은 돌테두리가 몇 겹으로 이어져 있다. 흙에는 최근 손질한 자국이 있고 덩굴이 잡아매어져 있다.",
            combatScreenText = "천막 뒤 비탈에 낮은 돌테두리가 몇 겹으로 이어져 있다. 흙에는 최근 손질한 자국이 있고 덩굴이 잡아매어져 있다.",
            notebookText = "주변 탐색 결과 비탈의 돌테두리, 손질된 흙과 묶어 둔 덩굴을 확인함.",
            imageName = "RemakeV1/Clues/OBS_STONE_EDGED_SLOPE_v1",
        },
        new FieldObservation
        {
            id = "OBS_COVERED_ROCK_GAP",
            floor = 2,
            routeId = "R02-C",
            title = "나뭇가지로 덮은 바위 틈",
            screenText = "바위 틈에 마른 가지로 덮은 구덩이가 있다. 안쪽 자루에는 견과와 말린 과일이 남아 있다.",
            combatScreenText = "전투가 끝난 자리의 바위 틈에 마른 가지로 덮은 구덩이가 있다. 안쪽 자루에는 견과와 말린 과일이 남아 있다.",
            notebookText = "주변 탐색 결과 바위 틈의 덮인 구덩이와 견과·말린 과일이 든 자루를 확인함.",
            imageName = "RemakeV1/Clues/OBS_COVERED_ROCK_GAP_v1",
        },
        new FieldObservation
        {
            id = "OBS_HORN_KNOT",
            floor = 5,
            routeId = "R03-A",
            title = "밧줄에 매단 뿔",
            screenText = "야영지 가장자리에 높게 묶은 밧줄과 뿔이 걸려 있다. 밧줄에는 손때 묻은 매듭이 여러 개 남아 있다.",
            combatScreenText = "야영지 가장자리에 높게 묶은 밧줄과 뿔이 걸려 있다. 밧줄에는 손때 묻은 매듭이 여러 개 남아 있다.",
            notebookText = "주변 탐색 결과 야영지 외곽의 밧줄과 신호용 뿔을 확인함.",
            imageName = "RemakeV1/Clues/OBS_HORN_KNOT_v1",
        },
        new FieldObservation
        {
            id = "OBS_LOW_PASSAGE_BARRIER",
            floor = 5,
            routeId = "R03-B",
            title = "길목의 낮은 장벽",
            screenText = "협곡의 좁은 길목에 통나무와 돌로 쌓은 낮은 장벽이 있다. 바깥쪽 끝은 정리되어 있고 안쪽은 비어 있다.",
            combatScreenText = "협곡의 좁은 길목에 통나무와 돌로 쌓은 낮은 장벽이 있다. 바깥쪽 끝은 정리되어 있고 안쪽은 비어 있다.",
            notebookText = "주변 탐색 결과 협곡 길목의 통나무·돌 장벽과 바깥 향 배치를 확인함.",
            imageName = "RemakeV1/Clues/OBS_LOW_PASSAGE_BARRIER_v1",
        },
        new FieldObservation
        {
            id = "OBS_FOREST_BARRICADE",
            floor = 5,
            routeId = "R03-C",
            title = "숲을 향한 목책",
            screenText = "천막 바깥에서 숲을 향해 세워진 목책이 확인된다. 목책 위쪽 끝에는 흰 천 조각이 묶여 있다.",
            combatScreenText = "천막 바깥에서 숲을 향해 세워진 목책이 확인된다. 목책 위쪽 끝에는 흰 천 조각이 묶여 있다.",
            notebookText = "주변 탐색 결과 숲 방향 목책과 흰 천 표식을 확인함.",
            imageName = "RemakeV1/Clues/OBS_FOREST_BARRICADE_v1",
        },
        new FieldObservation
        {
            id = "OBS_SHRINE_WHEEL_TRACKS",
            floor = 8,
            routeId = "FARM-A",
            title = "한 방향으로 이어진 바퀴 자국",
            screenText = "천막 사이로 같은 방향의 바퀴 자국과 운반 흔적이 겹쳐 있다. 짐 꾸러미가 길 안쪽으로 흩어져 있다.",
            combatScreenText = "천막 사이로 같은 방향의 바퀴 자국과 운반 흔적이 겹쳐 있다. 짐 꾸러미가 길 안쪽으로 흩어져 있다.",
            notebookText = "주변 탐색 결과 한 방향으로 이어진 바퀴 자국과 운반 흔적을 확인함.",
            imageName = "RemakeV1/Clues/OBS_SHRINE_WHEEL_TRACKS_v2",
        },
        new FieldObservation
        {
            id = "OBS_COVERED_SPACE",
            floor = 8,
            routeId = "FARM-B",
            title = "덮개로 가린 자리",
            screenText = "나무와 덮개로 가린 공간이 나타난다. 안쪽 출입구는 좁게 막혀 있고 바닥에 웅크린 자국이 남아 있다.",
            combatScreenText = "전투가 끝난 자리에서 나무와 덮개로 가린 공간이 나타난다. 안쪽 출입구는 좁게 막혀 있고 바닥에 웅크린 자국이 남아 있다.",
            notebookText = "주변 탐색 결과 덮개로 가린 공간과 좁아진 안쪽 출입구를 확인함.",
            imageName = "RemakeV1/Clues/OBS_COVERED_SPACE_v1",
        },
        new FieldObservation
        {
            id = "OBS_FOOD_AND_BANDAGES",
            floor = 8,
            routeId = "FARM-C",
            title = "남겨진 식량과 붕대",
            screenText = "길가에 마른 식량 자루와 절반 소모된 붕대 뭉치가 놓여 있다. 옆에는 물을 데운 흔적과 짚으로 덮은 자리가 있다.",
            combatScreenText = "길가에 마른 식량 자루와 절반 소모된 붕대 뭉치가 놓여 있다. 옆에는 물을 데운 흔적과 짚으로 덮은 자리가 있다.",
            notebookText = "주변 탐색 결과 잔여 식량·소모된 붕대, 물을 데운 흔적과 짚으로 덮은 자리를 확인함.",
            imageName = "RemakeV1/Clues/OBS_FOOD_AND_BANDAGES_v1",
        },
    };
    public static IReadOnlyList<FieldObservation> All { get; } = System.Array.AsReadOnly(Entries);

    public static FieldObservation GetById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        var observation = Entries.FirstOrDefault(entry => entry.id == id);
        if (observation == null) Debug.LogWarning($"[FieldObservationCatalog] 알 수 없는 단서 ID '{id}'");
        return observation;
    }

    public static FieldObservation GetForRoute(int floor, string routeId)
        => Entries.FirstOrDefault(entry => entry.floor == floor && entry.routeId == routeId);

    // 이전 검증 코드의 호출 호환만 유지한다. 본편은 실제 경로 ID를 사용한다.
    public static string IdForLegacyCombatRow(int rowIndex) => rowIndex switch
    {
        1 => TornBasketId,
        3 => ForestBarricadeId,
        _ => null
    };
}
