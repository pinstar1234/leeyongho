Unity Comic Panels

Negative = 시설이 없을 때 (나쁜 상황)
Positive = 시설이 있을 때 (긍정적 상황)
Hospital / School / Police / FireStation
Page_01 / Page_02 : 페이지 순서
Panel_01.png ... : 왼쪽에서 오른쪽, 위에서 아래 순서
PNG의 투명 영역은 원본 컷의 사선과 테두리를 유지합니다.

전체 캔버스 버전: 같은 페이지의 모든 PNG는 원본 페이지와 같은 크기이며, 컷의 위치도 이미 배치되어 있습니다.
Unity Canvas Scaler: Scale With Screen Size, Reference Resolution 1920 x 1080.
흰색 Background 위에 UI Image들을 같은 크기의 Stretch RectTransform으로 배치합니다.
Image Type Simple, Preserve Aspect 끔. 각 컷의 시작 anchoredPosition.y=1080, 끝 y=0.
Timeline 또는 Animation에서 컷별 시작 시간을 순차적으로 설정합니다.
필요하면 RectMask2D로 화면 외부를 가립니다.
원본 크기: 일부 Negative 페이지 1672 x 941, 나머지 1920 x 1080.
모든 이미지를 동시에 로드할 경우 메모리 사용량이 커질 수 있으므로 페이지 단위로 로드하세요.
