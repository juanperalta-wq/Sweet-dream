using UnityEngine;
using UnityEngine.AI;

public class RoamState : IState
{
    private readonly NavMeshPath patrolPath = new();
    private StateMachine stateMachine;
    private EnemyController enemyController;

    private ZoneNode currentNode;
    private ZoneNode previousNode;
    private PatrolZone currentZone;

    private float waitTimer;
    private int visitedNodes;
    private int targetNodesToVisit;

    // Solo la primera vez que arranca el estado usamos StartingNode.
    // Las siguientes veces (por ejemplo, al volver de SearchState) retomamos
    // desde el nodo más cercano a la posición actual del enemigo.
    private bool hasStartedOnce = false;

    public RoamState(StateMachine stateMachine, EnemyController enemyController)
    {
        this.stateMachine = stateMachine;
        this.enemyController = enemyController;
    }

    public void Enter()
    {
        enemyController.ResetAlertState();
        enemyController.SetAgentSpeed(enemyController.PatrolSpeed);

        if (!hasStartedOnce)
        {
            currentNode = enemyController.StartingNode;
            hasStartedOnce = true;
        }
        else
        {
            currentNode = FindNearestReachableNode();
        }

        if (currentNode == null)
        {
            Debug.LogError("RoamState: no hay nodo válido para iniciar patrulla.");
            return;
        }

        currentZone = currentNode.Zone;
        previousNode = null;
        visitedNodes = 0;

        targetNodesToVisit = Random.Range(enemyController.MinNodesPerZone, enemyController.MaxNodesPerZone + 1);

        enemyController.MoveTo(currentNode.transform.position);
        waitTimer = enemyController.NodeWaitTime;
    }

    public void Update()
    {
        // La sospecha sube al ver u oír al jugador (EnemyController.UpdateSuspicion).
        if (enemyController.Suspicion >= 1f)
        {
            stateMachine.ChangeState(enemyController.ChaseState);
            return;
        }
        if (enemyController.Suspicion >= enemyController.CurrentInvestigateThreshold)
        {
            stateMachine.ChangeState(enemyController.InvestigateState);
            return;
        }
        enemyController.SetAgentSpeed(enemyController.PatrolSpeed);

        if (!enemyController.HasReachedDestination())
            return;

        waitTimer -= Time.deltaTime;

        if (waitTimer <= 0f)
        {
            MoveToNextNode();
            waitTimer = enemyController.NodeWaitTime;
        }
    }
    public void Exit()
    {
        enemyController.StopMoving();
    }

    // Busca el nodo alcanzable más cercano a la posición actual del enemigo,
    // recorriendo todas las zonas de patrullaje. Se usa al retomar la patrulla
    // después de perseguir/buscar al jugador desde cualquier punto del mapa.
    private ZoneNode FindNearestReachableNode()
    {
        ZoneNode nearest = null;
        float nearestDist = Mathf.Infinity;

        foreach (PatrolZone zone in enemyController.PatrolZones)
        {
            foreach (ZoneNode node in zone.Nodes)
            {
                float dist = Vector3.Distance(enemyController.transform.position, node.transform.position);

                if (dist < nearestDist && CanReachNode(node))
                {
                    nearestDist = dist;
                    nearest = node;
                }
            }
        }

        // Fallback por si por algún motivo no se encontró ningún nodo alcanzable
        return nearest != null ? nearest : enemyController.StartingNode;
    }

    private void MoveToNextNode()
    {
        if (enemyController.IsOnAlert && MoveToAlertNode())
            return;

        visitedNodes++;

        if (visitedNodes >= targetNodesToVisit)
        {
            ChangeZone();
            return;
        }

        if (currentNode == null || currentNode.Neighbors.Count == 0)
            return;

        ZoneNode nextNode;

        if (currentNode.Neighbors.Count == 1)
        {
            nextNode = currentNode.Neighbors[0];
        }
        else
        {
            // Evitar volver inmediatamente al nodo anterior
            int attempts = 0;
            do
            {
                nextNode = currentNode.Neighbors[Random.Range(0, currentNode.Neighbors.Count)];
                attempts++;
            }
            while (nextNode == previousNode && attempts < 10);
        }

        if (!CanReachNode(nextNode))
        {
            return;
        }

        previousNode = currentNode;
        currentNode = nextNode;

        enemyController.MoveTo(currentNode.transform.position);
    }

    // En alerta ronda los nodos cercanos a donde te perdió.
    private bool MoveToAlertNode()
    {
        var nearby = new System.Collections.Generic.List<ZoneNode>();
        foreach (PatrolZone zone in enemyController.PatrolZones)
        foreach (ZoneNode node in zone.Nodes)
            if (node != currentNode && node != previousNode
                && Vector3.Distance(node.transform.position, enemyController.AlertPoint) <= enemyController.AlertPatrolRadius
                && CanReachNode(node))
                nearby.Add(node);

        if (nearby.Count == 0)
            return false;

        previousNode = currentNode;
        currentNode = nearby[Random.Range(0, nearby.Count)];
        currentZone = currentNode.Zone;
        enemyController.MoveTo(currentNode.transform.position);
        return true;
    }

    private void ChangeZone()
    {
        if (enemyController.PatrolZones.Length == 0)
            return;

        PatrolZone nextZone;
        int attempts = 0;

        do
        {
            nextZone = enemyController.PatrolZones[Random.Range(0, enemyController.PatrolZones.Length)];
            attempts++;
        }
        while (nextZone == currentZone && enemyController.PatrolZones.Length > 1 && attempts < 10);

        currentZone = nextZone;

        if (currentZone.Nodes.Count == 0)
            return;

        currentNode = currentZone.Nodes[Random.Range(0, currentZone.Nodes.Count)];
        previousNode = null;
        visitedNodes = 0;

        targetNodesToVisit = Random.Range(enemyController.MinNodesPerZone, enemyController.MaxNodesPerZone + 1);

        enemyController.MoveTo(currentNode.transform.position);
    }

    private bool CanReachNode(ZoneNode node)
    {
        return enemyController.CanPlanRoute(node.transform.position, patrolPath);
    }
}