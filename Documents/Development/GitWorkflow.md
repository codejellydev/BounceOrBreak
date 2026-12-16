# Git Workflow

## 브랜치 구조

```
main
└─ develop
   ├─ feat/gameplay
   ├─ feat/systems
   └─ feat/view
```

### main
- 출시 가능한 안정 버전
- 태그로 버전 관리 (v1.0.0, v1.1.0...). CI가 main 빌드 성공 시 생성
- 머지 전 develop에서 `bundleVersion` 증가, `CHANGELOG.md`에 그 버전 절 작성. 같은 버전이 이미 태그돼 있으면 빌드 실패
- 머지 전 develop에서 수동 빌드 권장

### develop
- 개발 통합 브랜치
- 모든 feature 브랜치의 병합 대상

### hotfix
- main에서 분기
- 수정 후 main, develop 양쪽 머지

### Feature 브랜치
- `feat/gameplay`: 핵심 규칙과 동작
- `feat/systems`: 공통 기반과 시스템
- `feat/view`: UI와 시청각 표현

---

## 네이밍 규칙

- Feature: `feat/[영역]`
- Hotfix: `hotfix/[이슈명]`

---

## 커밋 메시지

영어로 쓴다. 제목 한 줄을 쓰고, 세부가 필요하면 불릿으로 덧붙인다.

- 제목에는 변경 전체를 아우르는 내용을 쓴다
- 불릿 수는 작업량에 맞춘다. 제목으로 충분하면 쓰지 않고, 많아도 5개를 넘기지 않는다
- 이름이 바뀐 함수처럼 diff에서 바로 보이는 것은 나열하지 않는다

```
Retry failed requests

- Wait longer after each attempt
- Give up after the last attempt
```
