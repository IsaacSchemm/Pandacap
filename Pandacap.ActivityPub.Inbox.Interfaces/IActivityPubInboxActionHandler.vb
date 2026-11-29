Imports System.Threading
Imports Pandacap.ActivityPub.RemoteObjects.Models

''' <summary>
''' Exposes actions that Pandacap can take upon receiving an ActivityPub message.
''' </summary>
Public Interface IActivityPubInboxActionHandler
    ''' <summary>
    ''' Checks whether an actor is known to Pandacap, either as a follower of the Pandacap user or vice versa.
    ''' </summary>
    Function IsActorKnownAsync(actorId As String,
                               cancellationToken As CancellationToken) As Task(Of Boolean)

    ''' <summary>
    ''' Updates Pandacap's local follow / follower records for this actor (if any) to reflect their current profile.
    ''' </summary>
    Function UpdateRemoteActorAsync(actor As RemoteActor,
                                    cancellationToken As CancellationToken) As Task

    ''' <summary>
    ''' Mark Pandacap's follower record as either accepted or not.
    ''' </summary>
    Function MarkFollowerAsync(followActivityId As String,
                               actorId As String,
                               accepted As Boolean,
                               cancellationToken As CancellationToken) As Task

    ''' <summary>
    ''' Add a follow record to Pandacap, indicating that the remote ActivityPub actor is now following this account.
    ''' </summary>
    Function RecordFollowAsync(followActivityId As String,
                               actor As RemoteActor,
                               cancellationToken As CancellationToken) As Task


    ''' <summary>
    ''' Remove a follow record (if any) from Pandacap, indicating that the remote ActivityPub actor is no longer following this account.
    ''' </summary>
    Function EraseFollowAsync(actorId As String,
                              cancellationToken As CancellationToken) As Task

    ''' <summary>
    ''' Record a generic action of some sort that a remote ActivityPub actor took against the given Pandacap post, such as a Like or Announce.
    ''' </summary>
    Function RecordInteractionAsync(activityId As String,
                                    interactedWithPostId As String,
                                    actorId As String,
                                    activityType As String,
                                    cancellationToken As CancellationToken) As Task

    ''' <summary>
    ''' Remove Pandacap's record of an ActivityPub interaction.
    ''' </summary>
    ''' <remarks>This will not remove any side effects of the interaction (e.g. adding a post to the Shares inbox area for an Announce).</remarks>
    Function EraseInteractionAsync(activityId As String,
                                   actorId As String,
                                   cancellationToken As CancellationToken) As Task

    ''' <summary>
    ''' Adds a remote ActivityPub actor's repost (an Announce of another post) to the Shared section of the Pandacap inbox.
    ''' </summary>
    ''' <remarks>Announcements from actors that Pandacap does not follow will be ignored.</remarks>
    Function RecordAnnouncementAsync(announcingActor As RemoteActor,
                                     announceActivityId As String,
                                     objectId As String,
                                     cancellationToken As CancellationToken) As Task

    ''' <summary>
    ''' Removes a ActivityPub actor's repost (an Announce of another post) from the Pandacap inbox.
    ''' </summary>
    Function EraseAnnouncementAsync(announceActivityId As String,
                                    actorId As String,
                                    cancellationToken As CancellationToken) As Task

    ''' <summary>
    ''' Adds a remote ActivityPub actor's post to Pandacap.
    ''' </summary>
    ''' <remarks>
    ''' Replies and mentions will be recorded in the Notifications section of Pandacap;
    ''' other posts will be added to the Inbox if Pandacap follows the actor.
    ''' </remarks>
    Function RecordPostAsync(sendingActor As RemoteActor,
                             post As RemotePost,
                             cancellationToken As CancellationToken) As Task

    ''' <summary>
    ''' Checks whether Pandacap has a remote ActivityPub post already stored in the Inbox, Notifications, and/or Favorites sections.
    ''' </summary>
    Function IsPostKnownAsync(postId As String,
                              cancellationToken As CancellationToken) As Task(Of Boolean)

    ''' <summary>
    ''' Updates Pandacap's copy of an existing ActivityPub post as it appears in the Notifications section.
    ''' </summary>
    ''' <remarks>Posts which exist in Favorites or the Inbox are not updated.</remarks>
    Function UpdatePostAsync(sendingActor As RemoteActor,
                             post As RemotePost,
                             cancellationToken As CancellationToken) As Task

    ''' <summary>
    ''' Removes Pandacap's copy (if any) of an existing ActivityPub post stored in the Inbox, Notifications, and/or Favorites sections.
    ''' </summary>
    Function ErasePostAsync(sendingActorId As String,
                            postId As String,
                            cancellationToken As CancellationToken) As Task
End Interface
