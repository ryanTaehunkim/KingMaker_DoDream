public interface IDroppable
{
    // 서버에서만 호출
    void ServerDrop(PlayerStateList holder);
}