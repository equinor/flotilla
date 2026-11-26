using Api.Database.Models;
using Clipper2Lib;

namespace Api.Services
{
    public interface IAreaPolygonService
    {
        public bool MissionTasksAreInsideAreaPolygon(
            List<TaskDefinition> missionTasks,
            AreaPolygon? areaPolygon
        );

        public bool IsPositionInsidePolygon(
            List<PolygonPoint> polygon,
            Position position,
            double zMin,
            double zMax
        );

        public bool DoPolygonsOverlap(AreaPolygon polygonA, AreaPolygon polygonB);
    }

    public class AreaPolygonService : IAreaPolygonService
    {
        public bool MissionTasksAreInsideAreaPolygon(
            List<TaskDefinition> missionTasks,
            AreaPolygon? areaPolygon
        )
        {
            if (areaPolygon == null)
                return true;

            foreach (var missionTask in missionTasks)
            {
                var robotPosition = missionTask.RobotPose.Position;
                if (
                    !IsPositionInsidePolygon(
                        areaPolygon.Positions,
                        robotPosition,
                        areaPolygon.ZMin,
                        areaPolygon.ZMax
                    )
                )
                {
                    return false;
                }
            }

            return true;
        }

        public bool IsPositionInsidePolygon(
            List<PolygonPoint> polygon,
            Position position,
            double zMin,
            double zMax
        )
        {
            var x = position.X;
            var y = position.Y;
            var z = position.Z;

            if (z < zMin || z > zMax)
            {
                return false;
            }

            // Ray-casting algorithm for checking if the point is inside the polygon
            var inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                var xi = polygon[i].X;
                var yi = polygon[i].Y;
                var xj = polygon[j].X;
                var yj = polygon[j].Y;

                var intersect =
                    ((yi > y) != (yj > y)) && (x < (xj - xi) * (y - yi) / (yj - yi) + xi);
                if (intersect)
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        public bool DoPolygonsOverlap(AreaPolygon polygonA, AreaPolygon polygonB)
        {
            if (polygonA.Positions.Count < 3 || polygonB.Positions.Count < 3)
                return false;

            if (polygonA.ZMax < polygonB.ZMin || polygonB.ZMax < polygonA.ZMin)
                return false;

            var subject = new PathsD { ToPathD(polygonA.Positions) };
            var clip = new PathsD { ToPathD(polygonB.Positions) };

            var intersection = Clipper.Intersect(subject, clip, FillRule.NonZero);
            return intersection.Count > 0;
        }

        private static PathD ToPathD(List<PolygonPoint> points) =>
            [.. points.Select(p => new PointD(p.X, p.Y))];
    }
}
