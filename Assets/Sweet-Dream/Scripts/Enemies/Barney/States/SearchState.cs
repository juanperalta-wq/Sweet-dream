using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using DulceSueño.Algorithms;

public class SearchState : IState
{
    private StateMachine stateMachine;
    private EnemyController enemyController;

    // Tiempo total buscando antes de rendirse
    private float searchDuration = 20f;
    private float searchTimer;

    // Rotacion al llegar a un punto
    private int lookStepIndex = 0;
    private float[] lookAngles = { 0f, 60f, -60f, 120f, -120f };
    private Quaternion baseRotation;
    private bool isLooking = false;

    // Suavizado de la rotacion
    private const float LookRotationSpeed = 4f;
    private const float LookAngleThreshold = 3f;
    private float lookInterval = 1f;
    private float lookHoldTimer = 0f;

    // Busqueda activa: el radio crece con el tiempo sin encontrar al jugador
    private const float MinSearchRadius = 5f;
    private const float MaxSearchRadius = 15f;

    // Cuanto premiamos a un nodo por continuar la direccion del jugador
    private const float DirectionAlignmentWeight = 6f;

    // Memoria de nodos ya revisados recientemente
    private Dictionary<ZoneNode, float> recentlySearched = new Dictionary<ZoneNode, float>();
    private const float NodeMemoryDuration = 30f;

    // Duda ocasional antes de moverse a un nuevo nodo
    private bool isHesitating = false;
    private float hesitationTimer = 0f;
    private const float HesitationCooldown = 4f;
    private float lastHesitationTime = -10f;

    // Anti-stuck
    private float stuckTimer;
    private Vector3 lastPosition;
    private const float StuckInterval = 1.5f;
    private const float StuckMinMovement = 0.1f;

    // Último ruido escuchado mientras busca.
    private int lastNoiseCounter;

    public SearchState(StateMachine stateMachine, EnemyController enemyController)
    {
        this.stateMachine = stateMachine;
        this.enemyController = enemyController;
    }

    public void Enter()
    {

        enemyController.SetAgentSpeed(enemyController.WalkSpeed * 1.3f);
        enemyController.MoveTo(enemyController.SearchOrigin);
        searchTimer = searchDuration;
        lookStepIndex = 0;
        lookInterval = 1f;
        lookHoldTimer = 0f;
        isLooking = false;
        isHesitating = false;
        hesitationTimer = 0f;

        recentlySearched.Clear();

        lastPosition = enemyController.transform.position;
        stuckTimer = 0f;
        lastNoiseCounter = enemyController.LastNoiseCounter;
    }

    public void Update()
    {
        if (enemyController.CanSeePlayer())
        {
            stateMachine.ChangeState(enemyController.ChaseState);
            return;
        }

        // Mientras busca, si oye un ruido reciente va hacia él y alarga la búsqueda.
        if (enemyController.LastNoiseCounter != lastNoiseCounter)
        {
            lastNoiseCounter = enemyController.LastNoiseCounter;
            if (enemyController.HasRecentNoise(1.5f))
            {
                enemyController.MoveTo(enemyController.LastNoisePosition);
                isLooking = false;
                isHesitating = false;
                hesitationTimer = 0f;
                searchTimer = Mathf.Max(searchTimer, 8f);
                lastPosition = enemyController.transform.position;
                stuckTimer = 0f;
            }
        }

        searchTimer -= Time.deltaTime;
        if (searchTimer <= 0f)
        {
            enemyController.StartAlert();
            stateMachine.ChangeState(enemyController.RoamState);
            return;
        }

        UpdateSearchIntensity();
        CleanExpiredNodeMemory();

        if (isHesitating)
        {
            hesitationTimer -= Time.deltaTime;
            if (hesitationTimer <= 0f)
            {
                isHesitating = false;
                MoveToNearbyNode();
            }
            return;
        }

        if (!enemyController.HasReachedDestination())
        {
            if (!enemyController.IsTurning)
                CheckIfStuck();
            return;
        }

        HandleLookingPhase();
    }

    public void Exit()
    {
        enemyController.StopMoving();
    }

    // Cuanto mas tiempo pasa sin encontrar al jugador, mas nervioso se mueve
    private void UpdateSearchIntensity()
    {
        float progress = 1f - (searchTimer / searchDuration);

        if (progress > 0.66f)
        {
            enemyController.SetAgentSpeed(enemyController.WalkSpeed * 1.6f);
            lookInterval = 0.6f;
        }
        else
        {
            enemyController.SetAgentSpeed(enemyController.WalkSpeed * 1.3f);
            lookInterval = 1f;
        }
    }

    private void HandleLookingPhase()
    {
        if (!isLooking)
        {
            isLooking = true;
            lookStepIndex = 0;
            lookHoldTimer = 0f;
            baseRotation = enemyController.transform.rotation;
        }

        Quaternion target = baseRotation * Quaternion.Euler(0f, lookAngles[lookStepIndex], 0f);

        enemyController.RequestFacing(target, LookRotationSpeed);

        if (Quaternion.Angle(enemyController.transform.rotation, target) < LookAngleThreshold)
        {
            lookHoldTimer += Time.deltaTime;

            if (lookHoldTimer >= lookInterval)
            {
                lookHoldTimer = 0f;
                lookStepIndex++;

                if (lookStepIndex >= lookAngles.Length)
                {
                    isLooking = false;
                    MoveToNearbyNode();
                }
            }
        }
        else
        {
            lookHoldTimer = 0f;
        }
    }

    private readonly List<ZoneNode> candidateNodes = new();
    private readonly Dictionary<ZoneNode, float> candidateScores = new();
    private readonly NavMeshPath candidatePath = new();
    private readonly List<ZoneNode> expiredNodes = new();
    private static readonly float[] NodeWeights = { 0.6f, 0.3f, 0.1f };

    private void MoveToNearbyNode()
    {
        List<ZoneNode> candidates = CollectCandidateNodes();

        if (candidates.Count == 0)
        {
            return;
        }

        candidateScores.Clear();
        foreach (var candidate in candidates)
            candidateScores[candidate] = ComputeNodeScore(candidate);

        SortAlgorithms.InsertionSort(candidates, CompareCandidates);

        ZoneNode target = PickWeightedNode(candidates);

        bool canHesitate = Time.time - lastHesitationTime >= HesitationCooldown;
        if (canHesitate && Random.value < 0.35f)
        {
            lastHesitationTime = Time.time;
            isHesitating = true;
            hesitationTimer = Random.Range(0.4f, 1.2f);
            return;
        }

        recentlySearched[target] = Time.time;
        enemyController.MoveTo(target.transform.position);
    }

    private int CompareCandidates(ZoneNode a, ZoneNode b) => candidateScores[a].CompareTo(candidateScores[b]);

    private float ComputeNodeScore(ZoneNode node)
    {
        float distance = Vector3.Distance(enemyController.transform.position, node.transform.position);

        if (enemyController.LastSeenDirection != Vector3.zero)
        {
            Vector3 toNode = node.transform.position - enemyController.LastSeenPosition;
            toNode.y = 0f;

            if (toNode.sqrMagnitude > 0.01f)
            {
                float alignment = Vector3.Dot(toNode.normalized, enemyController.LastSeenDirection);
                distance -= alignment * DirectionAlignmentWeight;
            }
        }

        return distance;
    }

    private List<ZoneNode> CollectCandidateNodes()
    {
        var result = candidateNodes;
        result.Clear();

        float progress = 1f - (searchTimer / searchDuration);
        float radius = Mathf.Lerp(MinSearchRadius, MaxSearchRadius, progress);

        foreach (PatrolZone zone in enemyController.PatrolZones)
        {
            foreach (ZoneNode node in zone.Nodes)
            {
                if (recentlySearched.ContainsKey(node))
                    continue;

                float dist = Vector3.Distance(enemyController.transform.position, node.transform.position);

                if (dist <= radius && CanReachNode(node))
                    result.Add(node);
            }
        }

        // Con pocos nodos el radio puede quedar vacío: usa cualquier nodo alcanzable.
        if (result.Count == 0)
        {
            AddDistantNodes(result);

            // Ya los revisó todos: empieza otra ronda.
            if (result.Count == 0 && recentlySearched.Count > 0)
            {
                recentlySearched.Clear();
                AddDistantNodes(result);
            }
        }

        return result;
    }

    // Nodos sin revisar, excluyendo aquel en el que ya está parado.
    private void AddDistantNodes(List<ZoneNode> result)
    {
        foreach (PatrolZone zone in enemyController.PatrolZones)
        foreach (ZoneNode node in zone.Nodes)
            if (!recentlySearched.ContainsKey(node)
                && Vector3.Distance(enemyController.transform.position, node.transform.position) > 1f
                && CanReachNode(node))
                result.Add(node);
    }

    private ZoneNode PickWeightedNode(List<ZoneNode> sortedCandidates)
    {
        int poolSize = Mathf.Min(3, sortedCandidates.Count);

        float roll = Random.value;
        float acc = 0f;

        for (int i = 0; i < poolSize; i++)
        {
            acc += NodeWeights[i];
            if (roll <= acc)
                return sortedCandidates[i];
        }

        return sortedCandidates[0];
    }

    private void CleanExpiredNodeMemory()
    {
        expiredNodes.Clear();
        foreach (var entry in recentlySearched)
        {
            if (Time.time - entry.Value > NodeMemoryDuration)
                expiredNodes.Add(entry.Key);
        }

        foreach (var node in expiredNodes)
            recentlySearched.Remove(node);
    }

    private bool CanReachNode(ZoneNode node)
    {
        return enemyController.CanPlanRoute(node.transform.position, candidatePath);
    }

    private void CheckIfStuck()
    {
        stuckTimer += Time.deltaTime;

        if (stuckTimer >= StuckInterval)
        {
            float moved = Vector3.Distance(enemyController.transform.position, lastPosition);
            if (moved < StuckMinMovement)
            {
                enemyController.TryOpenNearbyDoor();
            }
            lastPosition = enemyController.transform.position;
            stuckTimer = 0f;
        }
    }
}